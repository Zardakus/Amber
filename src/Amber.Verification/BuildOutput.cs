using System.Text.RegularExpressions;

namespace Amber.Verification;

/// <summary>A compiler or MSBuild diagnostic. <see cref="File"/> is null for project-level errors (for example a failed restore).</summary>
public sealed record BuildDiagnostic(string? File, int Line, int Column, string Code, string Message);

public sealed record BuildResult(bool Succeeded, IReadOnlyList<BuildDiagnostic> Errors, string RawOutput);

/// <summary>Reads errors from <c>dotnet build</c> console output (forced to English by the process runner).</summary>
internal static partial class BuildOutput
{
    public static IReadOnlyList<BuildDiagnostic> ParseErrors(string output)
    {
        var errors = new List<BuildDiagnostic>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();
            var match = FileError().Match(line);
            BuildDiagnostic? diagnostic = null;
            if (match.Success)
            {
                diagnostic = new BuildDiagnostic(
                    match.Groups["file"].Value,
                    int.Parse(match.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture),
                    int.Parse(match.Groups["col"].Value, System.Globalization.CultureInfo.InvariantCulture),
                    match.Groups["code"].Value,
                    match.Groups["message"].Value.Trim());
            }
            else if (ProjectError().Match(line) is { Success: true } project)
            {
                diagnostic = new BuildDiagnostic(null, 0, 0, project.Groups["code"].Value, project.Groups["message"].Value.Trim());
            }

            // MSBuild can print the same error twice (once live, once in the summary).
            if (diagnostic is not null && seen.Add(line))
            {
                errors.Add(diagnostic);
            }
        }

        return errors;
    }

    [GeneratedRegex(@"^(?<file>.+?)\((?<line>\d+),(?<col>\d+)(?:,\d+,\d+)?\): error (?<code>[A-Za-z]+\d+): (?<message>.*?)(?: \[[^\]]+\])?$")]
    private static partial Regex FileError();

    [GeneratedRegex(@"^(?:.+? : )?error (?<code>[A-Za-z]+\d+): (?<message>.*?)(?: \[[^\]]+\])?$")]
    private static partial Regex ProjectError();
}
