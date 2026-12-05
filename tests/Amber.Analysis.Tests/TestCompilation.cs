using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Amber.Analysis.Tests;

/// <summary>Builds in-memory compilations so the analysis can be tested without MSBuild.</summary>
internal static class TestCompilation
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> s_platformReferences = new(() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList());

    public static CSharpCompilation Create(params string[] sources)
    {
        var trees = sources.Select((source, i) => CSharpSyntaxTree.ParseText(source, path: $"File{i}.cs"));
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            trees,
            s_platformReferences.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, "Test source does not compile:\n" + string.Join('\n', errors));
        return compilation;
    }

    public static ClassAnalysis Analyze(string className, string source, DependencyRuleSet? rules = null, string? method = null)
    {
        var compilation = Create(source);
        return new ClassAnalyzer(rules ?? DependencyRuleSet.LoadDefault())
            .Analyze(compilation, [compilation], className, method, projectDirectory: string.Empty);
    }

    public static MethodAnalysis Method(this ClassAnalysis analysis, string name) =>
        Assert.Single(analysis.Methods, m => m.Name == name);
}
