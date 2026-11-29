using Amber.Analysis.Loading;
using Amber.Analysis.Rules;

namespace Amber.Analysis;

public sealed record AnalyzeRequest(string ProjectPath, string ClassName, string? MethodName = null, string? RulesPath = null);

/// <summary>Entry point for analysis: load the project, then classify the class. No LLM involved.</summary>
public static class ProjectAnalysis
{
    public static async Task<ClassAnalysis> AnalyzeAsync(AnalyzeRequest request, CancellationToken cancellationToken = default)
    {
        var (_, analyzed) = await LoadAndAnalyzeAsync(request, cancellationToken).ConfigureAwait(false);
        return analyzed.Result;
    }

    /// <summary>Loads the project and analyzes the class, keeping both for later steps (prompt context, sandbox).</summary>
    public static async Task<(LoadedProject Project, AnalyzedClass Class)> LoadAndAnalyzeAsync(
        AnalyzeRequest request, CancellationToken cancellationToken = default)
    {
        var rules = request.RulesPath is null
            ? DependencyRuleSet.LoadDefault()
            : DependencyRuleSet.LoadFromFile(request.RulesPath);

        var project = await ProjectLoader.LoadAsync(request.ProjectPath, cancellationToken).ConfigureAwait(false);

        var analyzed = new ClassAnalyzer(rules).AnalyzeClass(
            project.Compilation,
            project.RelatedCompilations,
            request.ClassName,
            request.MethodName,
            Path.GetDirectoryName(project.ProjectPath)!,
            project.ProjectPath,
            project.TargetFramework);

        return (project, analyzed);
    }
}
