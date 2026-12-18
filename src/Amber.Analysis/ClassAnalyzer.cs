using Amber.Analysis.Context;
using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;

namespace Amber.Analysis;

/// <summary>
/// Classifies the public methods of one class or module, C# or Visual Basic, and builds the prompt context for the testable ones.
/// Works on compilations only, so it can be tested without MSBuild.
/// </summary>
public sealed class ClassAnalyzer
{
    private readonly DependencyRuleSet _rules;

    public ClassAnalyzer(DependencyRuleSet rules)
    {
        _rules = rules;
    }

    /// <param name="target">The compilation of the target project.</param>
    /// <param name="related">The compilations of the target and of the projects it references, so calls can be followed into them.</param>
    /// <param name="className">The class's metadata name, for example <c>LegacyPayroll.Ferias.ServicoFerias</c>.</param>
    /// <param name="methodName">Optional: analyze only the public methods with this name.</param>
    /// <param name="projectDirectory">Source paths in findings are reported relative to this directory.</param>
    public ClassAnalysis Analyze(
        Compilation target,
        IReadOnlyList<Compilation> related,
        string className,
        string? methodName,
        string projectDirectory,
        string projectPath = "",
        string targetFramework = "") =>
        AnalyzeClass(target, related, className, methodName, projectDirectory, projectPath, targetFramework).Result;

    /// <summary>Like <see cref="Analyze"/>, but keeps the symbols so contexts can be built per batch of methods.</summary>
    public AnalyzedClass AnalyzeClass(
        Compilation target,
        IReadOnlyList<Compilation> related,
        string className,
        string? methodName,
        string projectDirectory,
        string projectPath = "",
        string targetFramework = "")
    {
        var type = TargetResolver.ResolveClass(target, className);
        var methods = TargetResolver.ResolveMethods(type, methodName);

        var classifier = new DependencyClassifier(
            _rules,
            new SemanticModelProvider(related.Contains(target) ? related : [target, .. related]),
            path => RelativePath(projectDirectory, path));

        var construction = AnalyzeConstruction(type, classifier);

        var analyses = new List<MethodAnalysis>();
        var testable = new List<IMethodSymbol>();
        foreach (var method in methods)
        {
            var classification = classifier.Analyze(method);
            var findings = classification.Findings.ToList();
            var warnings = classification.Warnings.ToList();
            if (!method.IsStatic)
            {
                findings.AddRange(construction.Findings);
                warnings.AddRange(construction.Warnings);
            }

            var category = findings.Count == 0 ? MethodCategory.Testable : MethodCategory.NotTestable;
            if (category == MethodCategory.Testable)
            {
                testable.Add(method);
            }

            analyses.Add(new MethodAnalysis(
                method.Name,
                SymbolNames.SignatureOf(method),
                method.IsStatic,
                category,
                findings)
            {
                Warnings = warnings,
            });
        }

        var result = new ClassAnalysis(
            projectPath,
            targetFramework,
            SymbolNames.FullName(type),
            IsStaticClass(type),
            ConstructorDependencies(type, t => t.ToDisplayString(SymbolNames.ShortType)),
            construction.Findings,
            analyses,
            testable.Count > 0 ? ContextBuilder.Build(type, testable, target.Options) : null)
        {
            Language = target.Language,
        };

        return new AnalyzedClass(result, type, testable, target.Options);
    }

    /// <summary>
    /// A C# static class or a Visual Basic module: there is no instance to create. Roslyn reports a module as
    /// <see cref="TypeKind.Module"/> with <see cref="ITypeSymbol.IsStatic"/> false, although its members are all static.
    /// </summary>
    private static bool IsStaticClass(INamedTypeSymbol type) => type.IsStatic || type.TypeKind == TypeKind.Module;

    /// <summary>
    /// What stands in the way of creating an instance: instance field and property initializers always run,
    /// and at least one public constructor must be free of problematic dependencies.
    /// </summary>
    private static Classification AnalyzeConstruction(INamedTypeSymbol type, DependencyClassifier classifier)
    {
        if (IsStaticClass(type))
        {
            return new([], []);
        }

        if (type.IsAbstract)
        {
            return new([new DependencyFinding("abstract-class", "The class is abstract and cannot be instantiated", type.Name, null, [])], []);
        }

        var publicConstructors = type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public).ToList();
        if (publicConstructors.Count == 0)
        {
            return new([new DependencyFinding("no-public-constructor", "The class has no public constructor", type.Name, null, [])], []);
        }

        var initializers = InstanceInitializers(type)
            .Select(initializer => classifier.Analyze(initializer).Through("field initializer"))
            .ToList();
        var initializerWarnings = initializers.SelectMany(i => i.Warnings).ToList();
        if (initializers.Any(i => i.Findings.Count > 0))
        {
            return new(initializers.SelectMany(i => i.Findings).ToList(), initializerWarnings);
        }

        var perConstructor = publicConstructors
            .Select(c => classifier.Analyze(c).Through("constructor"))
            .ToList();

        // One clean constructor is enough: the test will use it. Its warnings matter only if every clean one has some.
        var clean = perConstructor.Where(c => c.Findings.Count == 0).ToList();
        if (clean.Count > 0)
        {
            return clean.Any(c => c.Warnings.Count == 0)
                ? new([], initializerWarnings)
                : new([], [.. initializerWarnings, .. clean.SelectMany(c => c.Warnings)]);
        }

        return new(
            perConstructor.SelectMany(c => c.Findings).ToList(),
            [.. initializerWarnings, .. perConstructor.SelectMany(c => c.Warnings)]);
    }

    private static IEnumerable<SyntaxNode> InstanceInitializers(INamedTypeSymbol type)
    {
        var seen = new HashSet<SyntaxNode>();
        foreach (var member in type.GetMembers())
        {
            if (member.IsStatic || member is not (IFieldSymbol or IPropertySymbol))
            {
                continue;
            }

            foreach (var reference in member.DeclaringSyntaxReferences)
            {
                // In Visual Basic, `Dim a, b As New T` gives two fields one initializer syntax: each runs, once is enough here.
                if (SymbolSyntax.Initializer(reference.GetSyntax()) is { } initializer && seen.Add(initializer))
                {
                    yield return initializer;
                }
            }
        }
    }

    /// <param name="typeName">Names a parameter's type: in the class's own language for the report, in C# for the prompt.</param>
    internal static IReadOnlyList<ConstructorDependency> ConstructorDependencies(INamedTypeSymbol type, Func<ITypeSymbol, string> typeName) =>
        type.InstanceConstructors
            .Where(c => c.DeclaredAccessibility == Accessibility.Public)
            .SelectMany(c => c.Parameters)
            .Select(p => new ConstructorDependency(p.Name, typeName(p.Type), KindOf(p.Type)))
            .DistinctBy(d => (d.ParameterName, d.TypeName))
            .ToList();

    private static DependencyKind KindOf(ITypeSymbol type) => type switch
    {
        { TypeKind: TypeKind.Interface } => DependencyKind.Interface,
        { TypeKind: TypeKind.Delegate } => DependencyKind.Delegate,
        { IsValueType: true } or { SpecialType: SpecialType.System_String } => DependencyKind.Value,
        { IsAbstract: true } => DependencyKind.AbstractClass,
        _ => DependencyKind.ConcreteClass,
    };

    private static string RelativePath(string baseDirectory, string path)
    {
        if (string.IsNullOrEmpty(baseDirectory) || !Path.IsPathRooted(path))
        {
            return path.Replace('\\', '/');
        }

        return Path.GetRelativePath(baseDirectory, path).Replace('\\', '/');
    }
}
