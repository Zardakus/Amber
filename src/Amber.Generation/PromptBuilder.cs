using System.Text;
using Amber.Analysis;
using Microsoft.Extensions.AI;

namespace Amber.Generation;

/// <summary>Builds the chat messages for one batch of methods. The output is deterministic, which recordings rely on.</summary>
public static class PromptBuilder
{
    private static readonly Lazy<string> s_system = new(() => ReadTemplate("system.md"));
    private static readonly Lazy<string> s_batch = new(() => ReadTemplate("batch.md"));

    public static string TestNamespace(AnalyzedClass target) =>
        target.Namespace.Length == 0 ? "Tests" : $"{target.Namespace}.Tests";

    public static string TestClassName(AnalyzedClass target) => $"{target.TypeName}Tests";

    public static IReadOnlyList<ChatMessage> Build(AnalyzedClass target, GenerationContext context)
    {
        var referenced = context.ReferencedTypes.Count == 0
            ? "// (none: the methods only use built-in types)\n"
            : string.Join("\n", context.ReferencedTypes.Select(t => t.Source));

        var user = s_batch.Value
            .Replace("{{ClassFullName}}", target.Result.ClassName, StringComparison.Ordinal)
            .Replace("{{MethodList}}", string.Join(", ", context.MethodNames.Select(m => $"`{m}`")), StringComparison.Ordinal)
            .Replace("{{ConstructionNotes}}", ConstructionNotes(target.Result), StringComparison.Ordinal)
            .Replace("{{ClassSource}}", context.ClassSource.TrimEnd(), StringComparison.Ordinal)
            .Replace("{{ReferencedTypes}}", referenced.TrimEnd(), StringComparison.Ordinal)
            .Replace("{{TestNamespace}}", TestNamespace(target), StringComparison.Ordinal)
            .Replace("{{TestClassName}}", TestClassName(target), StringComparison.Ordinal);

        return
        [
            new ChatMessage(ChatRole.System, s_system.Value.TrimEnd()),
            new ChatMessage(ChatRole.User, user.TrimEnd()),
        ];
    }

    /// <summary>How a test gets an instance (or why it doesn't need one), derived from the static analysis.</summary>
    internal static string ConstructionNotes(ClassAnalysis analysis)
    {
        if (analysis.IsStaticClass)
        {
            return "The class is static: call its methods directly.";
        }

        if (analysis.ConstructorDependencies.Count == 0)
        {
            return "Create the class with its parameterless constructor.";
        }

        var notes = new StringBuilder("Constructor dependencies:\n");
        foreach (var dependency in analysis.ConstructorDependencies)
        {
            var advice = dependency.Kind switch
            {
                DependencyKind.Interface or DependencyKind.AbstractClass => $"create it with `Substitute.For<{dependency.TypeName}>()` and configure only what the test needs",
                DependencyKind.Delegate => "pass a lambda",
                DependencyKind.Value => "pass a literal value",
                _ => "construct a real instance",
            };
            notes.Append("- `").Append(dependency.TypeName).Append(' ').Append(dependency.ParameterName).Append("`: ").Append(advice).Append('\n');
        }

        return notes.ToString().TrimEnd();
    }

    internal static string ReadTemplate(string name)
    {
        using var stream = typeof(PromptBuilder).Assembly.GetManifestResourceStream($"Amber.Generation.Prompts.{name}")
            ?? throw new InvalidOperationException($"Prompt template '{name}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
