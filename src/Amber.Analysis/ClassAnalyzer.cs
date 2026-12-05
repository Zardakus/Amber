using Amber.Analysis.Context;
using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Analysis;

/// <summary>
/// Classifies the public methods of one class and builds the prompt context for the testable ones.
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

        var constructionFindings = AnalyzeConstruction(type, classifier);

        var analyses = new List<MethodAnalysis>();
        var testable = new List<IMethodSymbol>();
        foreach (var method in methods)
        {
            var findings = classifier.Analyze(method).ToList();
            if (!method.IsStatic)
            {
                findings.AddRange(constructionFindings);
            }

            var category = findings.Count == 0 ? MethodCategory.Testable : MethodCategory.NotTestable;
            if (category == MethodCategory.Testable)
            {
                testable.Add(method);
            }

            analyses.Add(new MethodAnalysis(
                method.Name,
                method.ToDisplayString(SymbolNames.Signature),
                method.IsStatic,
                category,
                findings));
        }

        var result = new ClassAnalysis(
            projectPath,
            targetFramework,
            SymbolNames.FullName(type),
            type.IsStatic,
            ConstructorDependencies(type),
            constructionFindings,
            analyses,
            testable.Count > 0 ? ContextBuilder.Build(type, testable) : null);

        return new AnalyzedClass(result, type, testable);
    }

    /// <summary>
    /// What stands in the way of creating an instance: instance field and property initializers always run,
    /// and at least one public constructor must be free of problematic dependencies.
    /// </summary>
    private static IReadOnlyList<DependencyFinding> AnalyzeConstruction(INamedTypeSymbol type, DependencyClassifier classifier)
    {
        if (type.IsStatic)
        {
            return [];
        }

        if (type.IsAbstract)
        {
            return [new DependencyFinding("abstract-class", "The class is abstract and cannot be instantiated", type.Name, null, [])];
        }

        var publicConstructors = type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public).ToList();
        if (publicConstructors.Count == 0)
        {
            return [new DependencyFinding("no-public-constructor", "The class has no public constructor", type.Name, null, [])];
        }

        var initializerFindings = InstanceInitializers(type)
            .SelectMany(initializer => classifier.Analyze(initializer))
            .Select(f => f with { Via = ["field initializer", .. f.Via] })
            .ToList();
        if (initializerFindings.Count > 0)
        {
            return initializerFindings;
        }

        var perConstructor = publicConstructors
            .Select(c => classifier.Analyze(c).Select(f => f with { Via = ["constructor", .. f.Via] }).ToList())
            .ToList();

        // One clean constructor is enough: the test will use it.
        return perConstructor.Any(findings => findings.Count == 0)
            ? []
            : perConstructor.SelectMany(findings => findings).ToList();
    }

    private static IEnumerable<SyntaxNode> InstanceInitializers(INamedTypeSymbol type)
    {
        foreach (var member in type.GetMembers())
        {
            if (member.IsStatic || member is not (IFieldSymbol or IPropertySymbol))
            {
                continue;
            }

            foreach (var reference in member.DeclaringSyntaxReferences)
            {
                var initializer = reference.GetSyntax() switch
                {
                    VariableDeclaratorSyntax variable => variable.Initializer,
                    PropertyDeclarationSyntax property => property.Initializer,
                    _ => null,
                };

                if (initializer is not null)
                {
                    yield return initializer;
                }
            }
        }
    }

    private static IReadOnlyList<ConstructorDependency> ConstructorDependencies(INamedTypeSymbol type) =>
        type.InstanceConstructors
            .Where(c => c.DeclaredAccessibility == Accessibility.Public)
            .SelectMany(c => c.Parameters)
            .Select(p => new ConstructorDependency(p.Name, p.Type.ToDisplayString(SymbolNames.ShortType), KindOf(p.Type)))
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
