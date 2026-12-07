using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace Amber.Analysis.Tests;

/// <summary>Builds in-memory compilations so the analysis can be tested without MSBuild.</summary>
internal static class TestCompilation
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> s_platformReferences = new(() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList());

    /// <summary>The assemblies of the running .NET, which the test compilations reference.</summary>
    public static IReadOnlyList<MetadataReference> PlatformReferences => s_platformReferences.Value;

    /// <summary>The imports a new Visual Basic project gets from the .NET SDK.</summary>
    private static readonly string[] s_visualBasicImports =
    [
        "Microsoft.VisualBasic", "System", "System.Collections", "System.Collections.Generic",
        "System.Diagnostics", "System.Linq", "System.Threading.Tasks",
    ];

    public static CSharpCompilation Create(params string[] sources) => CreateWith([], sources);

    /// <summary>A C# compilation that also references <paramref name="references"/>, such as a Visual Basic library.</summary>
    public static CSharpCompilation CreateWith(IEnumerable<MetadataReference> references, params string[] sources)
    {
        var trees = sources.Select((source, i) => CSharpSyntaxTree.ParseText(source, path: $"File{i}.cs"));
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            trees,
            [.. s_platformReferences.Value, .. references],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        return Compiles(compilation);
    }

    /// <summary>
    /// A Visual Basic library with the defaults of a new project: <c>Option Strict Off</c>, <c>Option Explicit On</c>,
    /// <c>Option Infer On</c>, the SDK's imports, and a root namespace that Visual Basic adds to every type.
    /// </summary>
    public static VisualBasicCompilation CreateVisualBasic(string rootNamespace, params string[] sources) =>
        CreateVisualBasicLibrary("TestAssembly", rootNamespace, sources);

    public static VisualBasicCompilation CreateVisualBasicLibrary(string assemblyName, string rootNamespace, params string[] sources)
    {
        var trees = sources.Select((source, i) => VisualBasicSyntaxTree.ParseText(source, path: $"File{i}.vb"));
        var compilation = VisualBasicCompilation.Create(
            assemblyName,
            trees,
            s_platformReferences.Value,
            new VisualBasicCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                rootNamespace: rootNamespace,
                globalImports: GlobalImport.Parse(s_visualBasicImports),
                optionStrict: OptionStrict.Off,
                optionInfer: true,
                optionExplicit: true));

        return Compiles(compilation);
    }

    private static T Compiles<T>(T compilation)
        where T : Compilation
    {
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

    /// <summary>Analyzes a class or module of a Visual Basic library whose root namespace is <c>App</c>.</summary>
    public static ClassAnalysis AnalyzeVisualBasic(string className, string source, DependencyRuleSet? rules = null, string? method = null)
    {
        var compilation = CreateVisualBasic("App", source);
        return new ClassAnalyzer(rules ?? DependencyRuleSet.LoadDefault())
            .Analyze(compilation, [compilation], className, method, projectDirectory: string.Empty);
    }

    public static MethodAnalysis Method(this ClassAnalysis analysis, string name) =>
        Assert.Single(analysis.Methods, m => m.Name == name);
}
