using Microsoft.CodeAnalysis;

namespace Amber.Analysis;

/// <summary>
/// Finds the semantic model for any syntax tree of the target project or of the projects it references,
/// so call chains can be followed across project boundaries, including between C# and Visual Basic.
/// </summary>
internal sealed class SemanticModelProvider
{
    private readonly IReadOnlyList<Compilation> _compilations;
    private readonly Dictionary<SyntaxTree, SemanticModel?> _cache = [];

    public SemanticModelProvider(IReadOnlyList<Compilation> compilations)
    {
        _compilations = compilations;
    }

    public SemanticModel? GetSemanticModel(SyntaxTree tree)
    {
        if (_cache.TryGetValue(tree, out var cached))
        {
            return cached;
        }

        var owner = _compilations.FirstOrDefault(c => c.ContainsSyntaxTree(tree));
        var model = owner?.GetSemanticModel(tree);
        _cache[tree] = model;
        return model;
    }

    /// <summary>
    /// The symbol as declared in source, or null when its source isn't available. A project that references a project
    /// in the other language sees its symbols as metadata, without source; they are found again in that project's
    /// compilation by their documentation id.
    /// </summary>
    public ISymbol? SourceDefinition(ISymbol symbol)
    {
        if (symbol.DeclaringSyntaxReferences.Length > 0)
        {
            return symbol;
        }

        var definition = symbol.OriginalDefinition;
        if (definition.ContainingAssembly is not { } assembly
            || _compilations.FirstOrDefault(c => c.AssemblyName == assembly.Name) is not { } owner
            || DocumentationCommentId.CreateDeclarationId(definition) is not { } id)
        {
            return null;
        }

        return DocumentationCommentId.GetFirstSymbolForDeclarationId(id, owner) is { DeclaringSyntaxReferences.Length: > 0 } source
            ? source
            : null;
    }
}
