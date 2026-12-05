using Microsoft.CodeAnalysis;

namespace Amber.Analysis;

/// <summary>
/// Finds the semantic model for any syntax tree of the target project or of the projects it references,
/// so call chains can be followed across project boundaries.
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
}
