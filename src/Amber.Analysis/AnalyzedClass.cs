using Amber.Analysis.Context;
using Microsoft.CodeAnalysis;

namespace Amber.Analysis;

/// <summary>
/// The result of analyzing a class, together with the Roslyn symbols needed to build
/// a prompt context for any subset (batch) of its testable methods.
/// </summary>
public sealed class AnalyzedClass
{
    private readonly INamedTypeSymbol _type;
    private readonly IReadOnlyList<IMethodSymbol> _testable;

    internal AnalyzedClass(ClassAnalysis result, INamedTypeSymbol type, IReadOnlyList<IMethodSymbol> testable)
    {
        Result = result;
        _type = type;
        _testable = testable;
    }

    public ClassAnalysis Result { get; }

    /// <summary>The namespace of the class, or an empty string for the global namespace.</summary>
    public string Namespace => _type.ContainingNamespace.IsGlobalNamespace ? string.Empty : _type.ContainingNamespace.ToDisplayString();

    /// <summary>The simple name of the class, for example <c>ServicoFerias</c>.</summary>
    public string TypeName => _type.Name;

    /// <summary>Where the class is declared in source: one span per declaration (a partial class has several).</summary>
    public IReadOnlyList<SourceSpan> Declarations =>
        _type.DeclaringSyntaxReferences
            .Select(r => SymbolSyntax.Block(r.GetSyntax()))
            .Select(block => new SourceSpan(block.SyntaxTree.FilePath, block.Span.Start, block.Span.End))
            .ToList();

    /// <summary>The names of the testable methods, in source order and without duplicates (overloads share a name).</summary>
    public IReadOnlyList<string> TestableMethodNames => _testable.Select(m => m.Name).Distinct().ToList();

    /// <summary>The prompt context for the testable methods with these names (all overloads of each name).</summary>
    public GenerationContext BuildContext(IReadOnlyCollection<string> methodNames)
    {
        var batch = _testable.Where(m => methodNames.Contains(m.Name)).ToList();
        if (batch.Count == 0)
        {
            throw new ArgumentException("None of the given methods is testable.", nameof(methodNames));
        }

        return ContextBuilder.Build(_type, batch);
    }
}
