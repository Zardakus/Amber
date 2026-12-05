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

    private static readonly string s_toolDirectory = Path.Combine(Path.GetTempPath(), "amber", "tools", $"coverlet-{CoverletVersion}");

    /// <param name="targetAssembly">The target project's assembly name, for coverlet's include filter.</param>
    /// <param name="className">The class under test, as its full name.</param>
    /// <param name="testClass">The delivered test class to run.</param>
    public static async Task<CoverageOutcome> CollectAsync(
        Sandbox sandbox, string targetAssembly, string className, string testClass, CancellationToken cancellationToken)
    {
        var coverlet = await InstallAsync(cancellationToken).ConfigureAwait(false);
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
            s_rollForward).ConfigureAwait(false);

        if (!File.Exists(output))
        {
            return new CoverageOutcome(null, $"coverlet produced no report (exit code {result.ExitCode}): {LastLine(result)}");
        }

        var coverage = ClassCoverage.FromCoverletJson(await File.ReadAllTextAsync(output, cancellationToken).ConfigureAwait(false), className);
        return coverage is null
            ? new CoverageOutcome(null, $"coverlet's report has no data for {className}.")
            : new CoverageOutcome(coverage, null);
    }

    private static async Task<(string? Path, string? Problem)> InstallAsync(CancellationToken cancellationToken)
    {
        var executable = Path.Combine(s_toolDirectory, OperatingSystem.IsWindows() ? "coverlet.exe" : "coverlet");
        if (File.Exists(executable))
        {
            return (executable, null);
        }

        // Parallel runs (or tests) would otherwise install into the same folder at once.
        using (await TargetBuildLock.AcquireNamedAsync("coverlet-install", cancellationToken).ConfigureAwait(false))
        {
            if (File.Exists(executable))
            {
                return (executable, null);
            }

            var install = await ProcessRunner.RunAsync(
                "dotnet",
                ["tool", "install", "coverlet.console", "--version", CoverletVersion, "--tool-path", s_toolDirectory],
                Path.GetTempPath(),
                cancellationToken).ConfigureAwait(false);

            return File.Exists(executable)
                ? (executable, null)
                : (null, $"coverlet.console {CoverletVersion} could not be installed: {LastLine(install)}");
        }
    }

    /// <summary>The tool may target an older runtime than the only one installed (a CI agent with just .NET 10).</summary>
    private static readonly Dictionary<string, string> s_rollForward = new() { ["DOTNET_ROLL_FORWARD"] = "Major" };

    private static string LastLine(ProcessResult result) =>
        (result.StandardError + "\n" + result.StandardOutput).Trim().Split('\n').LastOrDefault()?.Trim() ?? "no output";
}
