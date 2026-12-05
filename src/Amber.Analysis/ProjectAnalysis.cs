using Amber.Analysis.Loading;
using Amber.Analysis.Rules;

namespace Amber.Analysis;

public sealed record AnalyzeRequest(string ProjectPath, string ClassName, string? MethodName = null, string? RulesPath = null);

/// <summary>Entry point for <c>amber analyze</c>: load the project, then classify the class. No LLM involved.</summary>
public static class ProjectAnalysis
{
    public static async Task<ClassAnalysis> AnalyzeAsync(AnalyzeRequest request, CancellationToken cancellationToken = default)
    {
        var rules = request.RulesPath is null
            ? DependencyRuleSet.LoadDefault()
            : DependencyRuleSet.LoadFromFile(request.RulesPath);

        var project = await ProjectLoader.LoadAsync(request.ProjectPath, cancellationToken).ConfigureAwait(false);

        return new ClassAnalyzer(rules).Analyze(
            project.Compilation,
            project.RelatedCompilations,
            request.ClassName,
            request.MethodName,
            Path.GetDirectoryName(project.ProjectPath)!,
            project.ProjectPath,
            project.TargetFramework);
    }
}
