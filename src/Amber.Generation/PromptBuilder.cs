using System.Text;
using Amber.Analysis;
using Microsoft.Extensions.AI;

namespace Amber.Generation;

/// <summary>
/// Builds the chat messages for one batch of methods. The output is deterministic, which recordings rely on.
/// A Visual Basic class gets its own batch template (the class in Visual Basic, then as C# sees it) and one more
/// section in the system prompt. The prompts of a C# class never change with it, so its recordings still replay.
/// </summary>
public static class PromptBuilder
{
    private static readonly Lazy<string> s_system = new(() => ReadTemplate("system.md"));
    private static readonly Lazy<string> s_batch = new(() => ReadTemplate("batch.md"));
    private static readonly Lazy<string> s_visualBasicSystem = new(() => ReadTemplate("visualbasic.md"));
    private static readonly Lazy<string> s_visualBasicBatch = new(() => ReadTemplate("batch-visualbasic.md"));

    /// <summary>How Roslyn names Visual Basic, in <see cref="ClassAnalysis.Language"/> and <see cref="GenerationContext.Language"/>.</summary>
    internal const string VisualBasic = "Visual Basic";

    public static string TestNamespace(AnalyzedClass target) =>
        target.Namespace.Length == 0 ? "Tests" : $"{target.Namespace}.Tests";

    public static string TestClassName(AnalyzedClass target) => $"{target.TypeName}Tests";

    public static IReadOnlyList<ChatMessage> Build(AnalyzedClass target, GenerationContext context)
    {
        var referenced = context.ReferencedTypes.Count == 0
            ? "// (none: the methods only use built-in types)\n"
            : string.Join("\n", context.ReferencedTypes.Select(t => t.Source));

        var visualBasic = context.Language == VisualBasic;
        var notes = visualBasic
            ? VisualBasicConstructionNotes(target, context)
            : ConstructionNotes(target.Result);

        var user = (visualBasic ? s_visualBasicBatch : s_batch).Value
            .Replace("{{ClassFullName}}", target.Result.ClassName, StringComparison.Ordinal)
            .Replace("{{MethodList}}", string.Join(", ", context.MethodNames.Select(m => $"`{m}`")), StringComparison.Ordinal)
            .Replace("{{ConstructionNotes}}", notes, StringComparison.Ordinal)
            .Replace("{{ClassSource}}", context.ClassSource.TrimEnd(), StringComparison.Ordinal)
            .Replace("{{CSharpView}}", context.CSharpView?.TrimEnd() ?? string.Empty, StringComparison.Ordinal)
            .Replace("{{ReferencedTypes}}", referenced.TrimEnd(), StringComparison.Ordinal)
            .Replace("{{TestNamespace}}", TestNamespace(target), StringComparison.Ordinal)
            .Replace("{{TestClassName}}", TestClassName(target), StringComparison.Ordinal);

        var system = visualBasic
            ? s_system.Value.TrimEnd() + "\n\n" + s_visualBasicSystem.Value.TrimEnd()
            : s_system.Value.TrimEnd();

        return
        [
            new ChatMessage(ChatRole.System, system),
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

        return DependencyNotes(analysis.ConstructorDependencies);
    }

    /// <summary>
    /// The same notes for a Visual Basic class, in C#: a module is called on its name, and the dependencies' types
    /// have their C# names (<c>string</c>, <c>IList&lt;Funcionario&gt;</c>), because the test declares them.
    /// </summary>
    internal static string VisualBasicConstructionNotes(AnalyzedClass target, GenerationContext context) =>
        target.Result.IsStaticClass
            ? $"`{target.TypeName}` is a Visual Basic `Module`, a static class to C#: call its methods on it, as `{target.TypeName}.{context.MethodNames[0]}(...)`."
            : DependencyNotes(target.TestConstructorDependencies);

    private static string DependencyNotes(IReadOnlyList<ConstructorDependency> dependencies)
    {
        if (dependencies.Count == 0)
        {
            return "Create the class with its parameterless constructor.";
        }

        var notes = new StringBuilder("Constructor dependencies:\n");
        foreach (var dependency in dependencies)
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
