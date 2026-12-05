using System.Text;
using Amber.Analysis;

namespace Amber.Cli.Output;

/// <summary>Human-readable output of <c>amber analyze</c>.</summary>
internal static class TextAnalysisWriter
{
    public static string Write(ClassAnalysis analysis, string currentDirectory, bool includeContext)
    {
        var text = new StringBuilder();
        var project = Path.GetRelativePath(currentDirectory, analysis.ProjectPath).Replace('\\', '/');
        var testable = analysis.Methods.Count(m => m.Category == MethodCategory.Testable);

        text.AppendLine($"Class    {analysis.ClassName}{(analysis.IsStaticClass ? " (static)" : string.Empty)}");
        text.AppendLine($"Project  {project} ({analysis.TargetFramework})");
        text.AppendLine();
        text.AppendLine($"Methods: {analysis.Methods.Count} ({testable} testable, {analysis.Methods.Count - testable} not testable)");

        foreach (var method in analysis.Methods)
        {
            var label = method.Category == MethodCategory.Testable ? "testable    " : "not testable";
            text.AppendLine($"  [{label}] {method.Signature}");
            foreach (var finding in method.Findings)
            {
                text.AppendLine($"                   {Describe(finding)}");
            }
        }

        if (analysis.ConstructorDependencies.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Constructor dependencies:");
            foreach (var dependency in analysis.ConstructorDependencies)
            {
                text.AppendLine($"  {dependency.TypeName} {dependency.ParameterName}: {Advice(dependency)}");
            }
        }

        if (analysis.Context is { } context)
        {
            text.AppendLine();
            var referenced = context.ReferencedTypes.Count == 0
                ? "none"
                : string.Join(", ", context.ReferencedTypes.Select(t => t.FullName));
            text.AppendLine($"Referenced source types in the prompt context: {referenced}");

            if (includeContext)
            {
                text.AppendLine();
                text.AppendLine("--- class (bodies only for testable methods) ---");
                text.Append(context.ClassSource);
                foreach (var type in context.ReferencedTypes)
                {
                    text.AppendLine();
                    text.AppendLine($"--- {type.Kind} {type.FullName} ---");
                    text.Append(type.Source);
                }
            }
            else
            {
                text.AppendLine("Use --context to print the full prompt context.");
            }
        }

        return text.ToString();
    }

    private static string Describe(DependencyFinding finding)
    {
        var where = finding.Location is { } location ? $" at {location}" : string.Empty;
        var via = finding.Via.Count > 0 ? $" (via {string.Join(" -> ", finding.Via)})" : string.Empty;
        return $"{finding.RuleId}: {finding.Description}: {finding.Symbol}{where}{via}";
    }

    private static string Advice(ConstructorDependency dependency) => dependency.Kind switch
    {
        DependencyKind.Interface => "interface, mock with NSubstitute",
        DependencyKind.AbstractClass => "abstract class, mock with NSubstitute",
        DependencyKind.Delegate => "delegate, pass a lambda",
        DependencyKind.Value => "value, pass a literal",
        _ => "concrete class, construct a real instance",
    };
}
