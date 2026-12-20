using Microsoft.CodeAnalysis;

namespace Amber.Analysis.Context;

/// <summary>Builds the prompt context for a batch of methods of the target class.</summary>
internal static class ContextBuilder
{
    /// <param name="options">The options of the target's compilation; a Visual Basic skeleton shows its <c>Option</c> settings.</param>
    public static GenerationContext Build(INamedTypeSymbol target, IReadOnlyList<IMethodSymbol> batch, CompilationOptions? options = null)
    {
        var visualBasic = target.Language == LanguageNames.VisualBasic;
        var classSource = visualBasic
            ? VisualBasicSkeletonRenderer.Render(target, batch, options)
            : ClassSkeletonRenderer.Render(target, batch);

        var referenced = new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);
        var roots = batch
            .SelectMany(m => m.Parameters.Select(p => p.Type).Append(m.ReturnType))
            .Concat(target.InstanceConstructors
                .Where(c => c.DeclaredAccessibility == Accessibility.Public)
                .SelectMany(c => c.Parameters.Select(p => p.Type)));

        void Add(IEnumerable<ITypeSymbol> types, Func<INamedTypeSymbol, bool>? only = null)
        {
            foreach (var type in types.SelectMany(Unwrap))
            {
                if (IsSourceType(type)
                    && (only is null || only(type))
                    && !SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, target.OriginalDefinition))
                {
                    referenced.TryAdd(SymbolNames.FullName(type), type.OriginalDefinition);
                }
            }
        }

        // Level 1: what the batch's methods and the target's constructors take and return.
        Add(roots);

        // A mock is configured with the types in its members' signatures (e.g. what ObterPorId returns),
        // so mocked types bring those along.
        var firstLevel = referenced.Values.ToList();
        Add(firstLevel
            .Where(t => t.TypeKind == TypeKind.Interface || t.IsAbstract)
            .SelectMany(t => t.GetMembers().OfType<IMethodSymbol>())
            .SelectMany(m => m.Parameters.Select(p => p.Type).Append(m.ReturnType)));

        // Enums have no further depth and the model can't guess their members, so include the ones
        // a test needs to set a referenced type's properties or constructor arguments.
        Add(
            referenced.Values.ToList().SelectMany(t => t.GetMembers()
                .OfType<IPropertySymbol>()
                .Select(p => p.Type)
                .Concat(t.InstanceConstructors.SelectMany(c => c.Parameters.Select(p => p.Type)))),
            only: t => t.TypeKind == TypeKind.Enum);

        var surfaces = referenced
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => TypeSurfaceRenderer.Render(pair.Value))
            .ToList();

        return new GenerationContext(batch.Select(m => m.Name).Distinct().ToList(), classSource, surfaces)
        {
            Language = target.Language,
            CSharpView = visualBasic ? CSharpApiRenderer.RenderClass(target) : null,
        };
    }

    /// <summary><c>IList&lt;Funcionario[]&gt;?</c> yields <c>IList&lt;T&gt;</c> and <c>Funcionario</c>.</summary>
    private static IEnumerable<INamedTypeSymbol> Unwrap(ITypeSymbol type)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                foreach (var inner in Unwrap(array.ElementType))
                {
                    yield return inner;
                }

                break;
            case INamedTypeSymbol named:
                yield return named;
                foreach (var argument in named.TypeArguments)
                {
                    foreach (var inner in Unwrap(argument))
                    {
                        yield return inner;
                    }
                }

                break;
        }
    }

    /// <summary>Types declared in source: BCL and NuGet types are left out because the model already knows them.</summary>
    private static bool IsSourceType(INamedTypeSymbol type) =>
        type.Locations.Any(l => l.IsInSource);
}
