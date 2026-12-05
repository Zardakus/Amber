using System.Text.Json;

namespace Amber.Analysis.Loading;

internal sealed record ProjectProperties(bool IsSdkStyle, IReadOnlyList<string> TargetFrameworks);

/// <summary>
/// Reads evaluated MSBuild properties with <c>dotnet msbuild -getProperty</c>. Evaluation takes
/// Directory.Build.props and imports into account, which reading the .csproj XML would miss.
/// </summary>
internal static class ProjectInspector
{
    public static async Task<ProjectProperties> InspectAsync(string projectPath, CancellationToken cancellationToken)
    {
        var result = await ProcessRunner.RunAsync(
            "dotnet",
            ["msbuild", projectPath, "-getProperty:UsingMicrosoftNETSdk", "-getProperty:TargetFramework", "-getProperty:TargetFrameworks"],
            Path.GetDirectoryName(projectPath)!,
            cancellationToken).ConfigureAwait(false);

        if (result.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
            throw new AmberAnalysisException($"MSBuild could not evaluate '{projectPath}':\n{detail.Trim()}");
        }

        return Parse(result.StandardOutput);
    }

    /// <summary>Parses the JSON that <c>-getProperty</c> prints when more than one property is requested.</summary>
    internal static ProjectProperties Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var properties = document.RootElement.GetProperty("Properties");

        string Get(string name) =>
            properties.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

        var frameworks = Get("TargetFrameworks")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (frameworks.Count == 0 && Get("TargetFramework") is { Length: > 0 } single)
        {
            frameworks.Add(single);
        }

        return new ProjectProperties(
            string.Equals(Get("UsingMicrosoftNETSdk"), "true", StringComparison.OrdinalIgnoreCase),
            frameworks);
    }
}
