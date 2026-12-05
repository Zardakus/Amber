using System.Text.Json;

namespace Amber.Verification.Mutation;

/// <summary>A mutant the delivered tests did not detect: a change to the code that no test noticed.</summary>
/// <param name="Line">1-based line of the mutated code.</param>
/// <param name="Mutator">Stryker's name for the change, for example "Equality mutation".</param>
/// <param name="Original">The code that was changed, on one line.</param>
/// <param name="Replacement">What it was changed to, on one line.</param>
/// <param name="Covered">False when no test even ran the mutated code (Stryker's NoCoverage).</param>
public sealed record SurvivingMutant(int Line, string Mutator, string Original, string Replacement, bool Covered);

/// <summary>
/// The result of mutation testing the target class with the delivered tests (Stryker.NET). Informational: it gates nothing.
/// The score follows mutation-testing-elements: detected (killed or timed out) over valid mutants
/// (detected, survived or not covered). Compile errors and ignored mutants don't count.
/// </summary>
public sealed record MutationScore(int Killed, int Timeout, int Survived, int NoCoverage, int CompileErrors, IReadOnlyList<SurvivingMutant> Survivors)
{
    public int Detected => Killed + Timeout;

    public int Valid => Detected + Survived + NoCoverage;

    public double? Score => Valid == 0 ? null : (double)Detected / Valid;

    /// <summary>Reads Stryker's JSON report (mutation-testing-elements schema) and keeps the mutants in the given source files.</summary>
    public static MutationScore? FromStrykerJson(string json, IReadOnlyCollection<string> sourceFiles)
    {
        using var document = JsonDocument.Parse(json);
        var files = sourceFiles.Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int killed = 0, timeout = 0, survived = 0, noCoverage = 0, compileErrors = 0;
        var survivors = new List<SurvivingMutant>();
        var found = false;

        foreach (var file in document.RootElement.GetProperty("files").EnumerateObject())
        {
            if (!files.Contains(Normalize(file.Name)))
            {
                continue;
            }

            found = true;
            var lines = file.Value.TryGetProperty("source", out var source) ? (source.GetString() ?? string.Empty).Split('\n') : [];
            foreach (var mutant in file.Value.GetProperty("mutants").EnumerateArray())
            {
                switch (mutant.GetProperty("status").GetString())
                {
                    case "Killed":
                        killed++;
                        break;
                    case "Timeout":
                        timeout++;
                        break;
                    case "CompileError":
                        compileErrors++;
                        break;
                    case "Survived":
                        survived++;
                        survivors.Add(Surviving(mutant, lines, covered: true));
                        break;
                    case "NoCoverage":
                        noCoverage++;
                        survivors.Add(Surviving(mutant, lines, covered: false));
                        break;
                    default:
                        break; // Ignored, Pending, RuntimeError: not part of the score
                }
            }
        }

        return found
            ? new MutationScore(killed, timeout, survived, noCoverage, compileErrors, survivors.OrderBy(s => s.Line).ToList())
            : null;
    }

    private static SurvivingMutant Surviving(JsonElement mutant, string[] lines, bool covered)
    {
        var location = mutant.GetProperty("location");
        var start = location.GetProperty("start");
        var end = location.GetProperty("end");
        var line = start.GetProperty("line").GetInt32();
        return new SurvivingMutant(
            line,
            mutant.GetProperty("mutatorName").GetString() ?? "unknown",
            OneLine(Slice(lines, line, start.GetProperty("column").GetInt32(), end.GetProperty("line").GetInt32(), end.GetProperty("column").GetInt32())),
            OneLine(mutant.TryGetProperty("replacement", out var replacement) ? replacement.GetString() ?? string.Empty : string.Empty),
            covered);
    }

    /// <summary>The source between two 1-based (line, column) positions, end exclusive.</summary>
    internal static string Slice(string[] lines, int startLine, int startColumn, int endLine, int endColumn)
    {
        if (startLine < 1 || endLine > lines.Length || endLine < startLine)
        {
            return string.Empty;
        }

        if (startLine == endLine)
        {
            var text = lines[startLine - 1];
            return Substring(text, startColumn - 1, endColumn - startColumn);
        }

        var parts = new List<string> { Substring(lines[startLine - 1], startColumn - 1, int.MaxValue) };
        parts.AddRange(lines[startLine..(endLine - 1)]);
        parts.Add(Substring(lines[endLine - 1], 0, endColumn - 1));
        return string.Join('\n', parts);
    }

    private static string Substring(string text, int start, int length)
    {
        start = Math.Clamp(start, 0, text.Length);
        return text.Substring(start, Math.Clamp(length, 0, text.Length - start));
    }

    /// <summary>Collapses whitespace to single spaces and shortens long code, so it fits a table cell.</summary>
    internal static string OneLine(string code)
    {
        var collapsed = string.Join(' ', code.Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length <= 80 ? collapsed : collapsed[..77] + "...";
    }

    private static string Normalize(string path) => Path.GetFullPath(path).Replace('\\', '/');
}
