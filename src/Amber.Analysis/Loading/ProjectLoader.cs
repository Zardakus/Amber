using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace Amber.Analysis.Loading;

/// <summary>The target project opened with Roslyn, plus the compilations of the projects it references.</summary>
public sealed record LoadedProject(
    string ProjectPath,
    string TargetFramework,
    Compilation Compilation,
    IReadOnlyList<Compilation> RelatedCompilations)
{
    /// <summary>The project's language, as Roslyn names it: <c>C#</c> or <c>Visual Basic</c>.</summary>
    public string Language => Compilation.Language;
}

/// <summary>
/// Checks the preconditions from the PRD (SDK-style, .NET 8+, compiles) and opens the project with MSBuildWorkspace.
/// The project can be C# (.csproj) or Visual Basic (.vbproj). Nothing is written to the target project.
/// </summary>
public static class ProjectLoader
{
    private const int MaxReportedErrors = 5;

    public static async Task<LoadedProject> LoadAsync(string projectPath, CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(projectPath);
        if (!File.Exists(fullPath))
        {
            throw new AmberAnalysisException($"Project file not found: {fullPath}");
        }

        if (!fullPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            && !fullPath.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase))
        {
            throw new AmberAnalysisException($"Expected a C# or Visual Basic project (.csproj or .vbproj), got: {Path.GetFileName(fullPath)}");
        }

        var properties = await ProjectInspector.InspectAsync(fullPath, cancellationToken).ConfigureAwait(false);
        if (!properties.IsSdkStyle)
        {
            throw new AmberAnalysisException(
                $"'{Path.GetFileName(fullPath)}' is not an SDK-style project. Amber supports SDK-style projects targeting .NET {TargetFramework.Minimum.Major} or later.");
        }

        var framework = TargetFramework.SelectHighestSupported(properties.TargetFrameworks)
            ?? throw new AmberAnalysisException(
                $"'{Path.GetFileName(fullPath)}' targets {Describe(properties.TargetFrameworks)}. Amber supports .NET {TargetFramework.Minimum.Major} or later (for example net8.0, net10.0).");

        var workspaceProperties = new Dictionary<string, string>(StringComparer.Ordinal);
        if (properties.TargetFrameworks.Count > 1)
        {
            workspaceProperties["TargetFramework"] = framework.Moniker;
        }

        using var workspace = MSBuildWorkspace.Create(workspaceProperties);
        var failures = new List<string>();
        using var _ = workspace.RegisterWorkspaceFailedHandler(e =>
        {
            if (e.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure)
            {
                failures.Add(e.Diagnostic.Message);
            }
        });

        Project project;
        try
        {
            project = await workspace.OpenProjectAsync(fullPath, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            throw new AmberAnalysisException($"Roslyn could not open '{fullPath}': {ex.Message}", ex);
        }

        // The language is the one Roslyn opened the project in, not the file extension.
        if (project.Language is not (LanguageNames.CSharp or LanguageNames.VisualBasic))
        {
            throw new AmberAnalysisException($"'{Path.GetFileName(fullPath)}' is a {project.Language} project. Amber reads C# and Visual Basic.");
        }

        project = await RestoreVisualBasicDefinesAsync(
            project, properties.TargetFrameworks.Count > 1 ? framework.Moniker : null, cancellationToken).ConfigureAwait(false);

        var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new AmberAnalysisException($"Roslyn could not compile '{fullPath}'.");

        EnsureCompiles(fullPath, compilation, failures);

        var related = new List<Compilation> { compilation };
        foreach (var dependency in project.ProjectReferences)
        {
            if (project.Solution.GetProject(dependency.ProjectId) is { } referenced
                && await referenced.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } referencedCompilation)
            {
                related.Add(referencedCompilation);
            }
        }

        return new LoadedProject(fullPath, framework.Moniker, compilation, related);
    }

    /// <summary>
    /// Puts back the conditional compilation constants that MSBuildWorkspace loses for Visual Basic projects outside
    /// Windows (see <see cref="VisualBasicDefines"/>), in the target and in the projects it references.
    /// </summary>
    private static async Task<Project> RestoreVisualBasicDefinesAsync(Project project, string? targetFramework, CancellationToken cancellationToken)
    {
        var solution = project.Solution;
        foreach (var candidate in solution.Projects.Where(VisualBasicDefines.AreMissing).ToList())
        {
            var framework = candidate.Id == project.Id ? targetFramework : null;
            if (candidate.FilePath is { } path
                && await ProjectInspector.ReadVisualBasicDefinesAsync(path, framework, cancellationToken).ConfigureAwait(false) is { } defines)
            {
                solution = VisualBasicDefines.Restore(solution, candidate.Id, defines);
            }
        }

        return solution.GetProject(project.Id)!;
    }

    private static void EnsureCompiles(string projectPath, Compilation compilation, IReadOnlyList<string> workspaceFailures)
    {
        var errors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        if (errors.Count == 0)
        {
            return;
        }

        var lines = errors.Take(MaxReportedErrors).Select(e => $"  {e}");
        var more = errors.Count > MaxReportedErrors ? $"\n  ... and {errors.Count - MaxReportedErrors} more" : string.Empty;
        var hints = workspaceFailures.Count > 0
            ? "\nMSBuild reported:\n" + string.Join('\n', workspaceFailures.Take(MaxReportedErrors).Select(f => $"  {f}"))
            : string.Empty;

        throw new AmberAnalysisException(
            $"The target project does not compile ({errors.Count} error(s)). Amber needs a project that builds; run 'dotnet build \"{projectPath}\"' first.\n"
            + string.Join('\n', lines) + more + hints);
    }

    private static string Describe(IReadOnlyList<string> frameworks) =>
        frameworks.Count == 0 ? "no target framework" : string.Join(", ", frameworks);
}
