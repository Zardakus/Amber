using Amber.Analysis.Loading;

namespace Amber.Verification.Coverage;

public sealed record CoverageOutcome(ClassCoverage? Coverage, string? Problem);

/// <summary>
/// Measures what the delivered tests cover with coverlet.console, run once after delivery. The tool is installed
/// on first use into Amber's temp folder (one copy shared by every run). It instruments the sandbox's copy of the
/// target assembly, never the user's build output. Failures are reported, never fatal: coverage is informational.
/// </summary>
public static class CoverageCollector
{
    public const string CoverletVersion = "10.1.1";

    /// <param name="targetAssembly">The target project's assembly name, for coverlet's include filter.</param>
    /// <param name="className">The class under test, as its full name.</param>
    /// <param name="testClass">The delivered test class to run.</param>
    public static async Task<CoverageOutcome> CollectAsync(
        Sandbox sandbox, string targetAssembly, string className, string testClass, CancellationToken cancellationToken)
    {
        var coverlet = await DotnetTool.InstallAsync("coverlet.console", CoverletVersion, "coverlet", cancellationToken).ConfigureAwait(false);
        if (coverlet.Path is null)
        {
            return new CoverageOutcome(null, coverlet.Problem);
        }

        var output = Path.Combine(sandbox.Directory, "coverage.json");
        var testAssembly = sandbox.TestAssemblyPath;
        var result = await ProcessRunner.RunAsync(
            coverlet.Path,
            [
                testAssembly,
                "--target", "dotnet",
                "--targetargs", $"\"{testAssembly}\" -noLogo -noColor -class \"{testClass}\"",
                "--include", $"[{targetAssembly}]*",
                "--format", "json",
                "--output", output,
            ],
            sandbox.Directory,
            cancellationToken,
            DotnetTool.RollForward).ConfigureAwait(false);

        if (!File.Exists(output))
        {
            return new CoverageOutcome(null, $"coverlet produced no report (exit code {result.ExitCode}): {DotnetTool.LastLine(result)}");
        }

        var coverage = ClassCoverage.FromCoverletJson(await File.ReadAllTextAsync(output, cancellationToken).ConfigureAwait(false), className);
        return coverage is null
            ? new CoverageOutcome(null, $"coverlet's report has no data for {className}.")
            : new CoverageOutcome(coverage, null);
    }
}
