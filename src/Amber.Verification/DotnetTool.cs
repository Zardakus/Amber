using Amber.Analysis.Loading;

namespace Amber.Verification;

/// <summary>
/// A .NET tool Amber runs but does not ship (coverlet, Stryker). It is installed on first use, at a pinned version,
/// into Amber's temp folder, and shared by every later run. It never touches the user's global or local tools.
/// </summary>
internal static class DotnetTool
{
    /// <summary>The tools may target an older runtime than the only one installed (a CI agent with just .NET 10).</summary>
    public static readonly IReadOnlyDictionary<string, string> RollForward = new Dictionary<string, string> { ["DOTNET_ROLL_FORWARD"] = "Major" };

    /// <returns>The tool's executable, or why it could not be installed.</returns>
    public static async Task<(string? Path, string? Problem)> InstallAsync(
        string packageId, string version, string command, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "amber", "tools", $"{packageId}-{version}");
        var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? $"{command}.exe" : command);
        if (File.Exists(executable))
        {
            return (executable, null);
        }

        // Parallel runs (or tests) would otherwise install into the same folder at once.
        using (await TargetBuildLock.AcquireNamedAsync($"install-{packageId}", cancellationToken).ConfigureAwait(false))
        {
            if (File.Exists(executable))
            {
                return (executable, null);
            }

            var install = await ProcessRunner.RunAsync(
                "dotnet",
                ["tool", "install", packageId, "--version", version, "--tool-path", directory],
                Path.GetTempPath(),
                cancellationToken).ConfigureAwait(false);

            return File.Exists(executable)
                ? (executable, null)
                : (null, $"{packageId} {version} could not be installed: {LastLine(install)}");
        }
    }

    public static string LastLine(ProcessResult result) =>
        (result.StandardError + "\n" + result.StandardOutput).Trim().Split('\n').LastOrDefault()?.Trim() is { Length: > 0 } line
            ? line
            : "no output";
}
