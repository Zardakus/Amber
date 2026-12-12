using System.Xml;
using System.Xml.Linq;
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
        var executable = Executable(directory, command);
        if (IsInstalled(directory, packageId, version, command))
        {
            return (executable, null);
        }

        // Parallel runs (or tests) would otherwise install into the same folder at once.
        using (await TargetBuildLock.AcquireNamedAsync($"install-{packageId}", cancellationToken).ConfigureAwait(false))
        {
            if (IsInstalled(directory, packageId, version, command))
            {
                return (executable, null);
            }

            // Whatever is left there is a broken install. dotnet tool install will not repair it (a leftover shim
            // "conflicts with an existing command"), so start over.
            if (Directory.Exists(directory))
            {
                try
                {
                    Directory.Delete(directory, recursive: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return (null, $"{packageId} {version} is incomplete in {directory} and could not be removed: {e.Message}");
                }
            }

            var install = await ProcessRunner.RunAsync(
                "dotnet",
                ["tool", "install", packageId, "--version", version, "--tool-path", directory],
                Path.GetTempPath(),
                cancellationToken).ConfigureAwait(false);

            return IsInstalled(directory, packageId, version, command)
                ? (executable, null)
                : (null, $"{packageId} {version} could not be installed: {LastLine(install)}");
        }
    }

    /// <summary>
    /// Whether the tool installed in <paramref name="directory"/> can run. The shim alone does not say so: a temp
    /// cleanup can empty the store the shim starts the tool from and leave the shim behind. So every entry point the
    /// package declares for <paramref name="command"/> (one per target framework) must still be in the store.
    /// </summary>
    internal static bool IsInstalled(string directory, string packageId, string version, string command)
    {
        // dotnet tool install keeps the package in .store/<id>/<version>/<id>/<version>, with id and version lowercase.
        var id = packageId.ToLowerInvariant();
        var normalizedVersion = version.ToLowerInvariant();
        var tools = Path.Combine(directory, ".store", id, normalizedVersion, id, normalizedVersion, "tools");
        if (!File.Exists(Executable(directory, command)) || !Directory.Exists(tools))
        {
            return false;
        }

        try
        {
            var settings = Directory.GetFiles(tools, "DotnetToolSettings.xml", SearchOption.AllDirectories);
            return settings.Length > 0 && settings.All(file => EntryPointExists(file, command));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
        {
            // Files went away while reading (another run repairing the folder) or are damaged: InstallAsync checks
            // again under the lock, and reinstalls if it is still broken.
            return false;
        }
    }

    public static string LastLine(ProcessResult result) =>
        (result.StandardError + "\n" + result.StandardOutput).Trim().Split('\n').LastOrDefault()?.Trim() is { Length: > 0 } line
            ? line
            : "no output";

    private static string Executable(string directory, string command) =>
        Path.Combine(directory, OperatingSystem.IsWindows() ? $"{command}.exe" : command);

    private static bool EntryPointExists(string settingsFile, string command)
    {
        var entryPoint = XDocument.Load(settingsFile).Descendants("Command")
            .FirstOrDefault(c => (string?)c.Attribute("Name") == command)?
            .Attribute("EntryPoint")?.Value;

        return entryPoint is { Length: > 0 } && File.Exists(Path.Combine(Path.GetDirectoryName(settingsFile)!, entryPoint));
    }
}
