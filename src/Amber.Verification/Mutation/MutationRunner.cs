using Amber.Analysis;
using Amber.Analysis.Loading;

namespace Amber.Verification.Mutation;

public sealed record MutationOutcome(MutationScore? Score, string? Problem);

/// <summary>
/// Mutation testing of the target class with the delivered tests, using Stryker.NET (opt-in: it is slow).
/// Stryker compiles the mutants in memory and swaps the target assembly in the sandbox's output only: the
/// user's source files are never changed. It is installed on first use, like coverlet.
/// </summary>
public static class MutationRunner
{
    public const string StrykerVersion = "5.2.0";

    /// <summary>
    /// Why a Visual Basic class gets no mutation score. Stryker.NET mutates C# and F# only, and its maintainers don't
    /// plan Visual Basic support; the issue also reports a crash on solutions that contain a <c>.vbproj</c>.
    /// </summary>
    public const string VisualBasicSkipped =
        "Stryker.NET mutates C# and F# only, so it was skipped for Visual Basic (https://github.com/stryker-mutator/stryker-net/issues/3666)";

    /// <summary>Whether Stryker.NET can mutate code in this language, as Roslyn names it.</summary>
    public static bool Supports(string language) => language != "Visual Basic";

    /// <param name="targetProjectPath">The project under test (the sandbox references it).</param>
    /// <param name="targetFramework">Passed explicitly: Stryker can't read a TFM set in a Directory.Build.props.</param>
    /// <param name="language">The target's language, as Roslyn names it. Visual Basic is skipped without running Stryker.</param>
    /// <param name="declarations">Where the target class is declared; only that code is mutated.</param>
    public static async Task<MutationOutcome> RunAsync(
        Sandbox sandbox,
        string targetProjectPath,
        string targetFramework,
        string language,
        IReadOnlyList<SourceSpan> declarations,
        CancellationToken cancellationToken)
    {
        if (!Supports(language))
        {
            return new MutationOutcome(null, VisualBasicSkipped);
        }

        var stryker = await DotnetTool.InstallAsync("dotnet-stryker", StrykerVersion, "dotnet-stryker", cancellationToken).ConfigureAwait(false);
        if (stryker.Path is null)
        {
            return new MutationOutcome(null, stryker.Problem);
        }

        var output = Path.Combine(sandbox.Directory, "stryker");
        var report = Path.Combine(output, "reports", "mutation-report.json");
        var arguments = Arguments(Path.GetFileName(targetProjectPath), Path.GetDirectoryName(Path.GetFullPath(targetProjectPath))!, targetFramework, declarations, output);

        // Stryker builds the sandbox, and through it the target project, like a sandbox build does.
        ProcessResult result;
        using (await TargetBuildLock.AcquireAsync(targetProjectPath, cancellationToken).ConfigureAwait(false))
        {
            result = await ProcessRunner.RunAsync(stryker.Path, arguments, sandbox.Directory, cancellationToken, DotnetTool.RollForward).ConfigureAwait(false);
        }

        if (!File.Exists(report))
        {
            return new MutationOutcome(null, $"Stryker produced no report (exit code {result.ExitCode}): {Reason(result)}");
        }

        var json = await File.ReadAllTextAsync(report, cancellationToken).ConfigureAwait(false);
        var score = MutationScore.FromStrykerJson(json, declarations.Select(d => d.FilePath).Distinct().ToList());
        return score is null
            ? new MutationOutcome(null, "Stryker's report has no mutants in the class's source files.")
            : new MutationOutcome(score, null);
    }

    internal static List<string> Arguments(
        string projectFileName, string projectDirectory, string targetFramework, IReadOnlyList<SourceSpan> declarations, string output)
    {
        List<string> arguments =
        [
            "--test-runner", "mtp", // xUnit v3 runs on Microsoft.Testing.Platform
            "--project", projectFileName,
            "--target-framework", targetFramework,
            "--reporter", "json",
            "--output", output,
            "--break-at", "0", // the score is reported, never a failure
            "--skip-version-check",
        ];

        // Only the class's own code: a span of characters in each file that declares it.
        foreach (var declaration in declarations)
        {
            var relative = Path.GetRelativePath(projectDirectory, declaration.FilePath).Replace('\\', '/');
            arguments.AddRange(["--mutate", $"**/{relative}{{{declaration.Start}..{declaration.End}}}"]);
        }

        return arguments;
    }

    /// <summary>Stryker prints its reason after a banner and progress lines; the last non-empty line is the useful one.</summary>
    private static string Reason(ProcessResult result) =>
        (result.StandardOutput + "\n" + result.StandardError)
            .Split('\n')
            .Select(l => l.Trim())
            .LastOrDefault(l => l.Length > 0 && !l.StartsWith('[')) ?? "no output";
}
