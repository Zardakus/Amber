using Microsoft.CodeAnalysis;

namespace Amber.Analysis;

/// <summary>Finds the class and methods the user asked for, with helpful errors when they don't exist.</summary>
internal static class TargetResolver
{
    public static INamedTypeSymbol ResolveClass(Compilation compilation, string className)
    {
        var type = compilation.GetTypeByMetadataName(className);
        if (type is not null && IsDeclaredIn(type, compilation))
        {
            if (type.TypeKind != TypeKind.Class)
            {
                throw new AmberAnalysisException($"'{className}' is a {type.TypeKind.ToString().ToLowerInvariant()}, not a class.");
            }

            return type;
        }

        var simpleName = className[(className.LastIndexOfAny(['.', '+']) + 1)..];
        var suggestions = AllSourceTypes(compilation.Assembly.GlobalNamespace)
            .Where(t => t.TypeKind == TypeKind.Class && string.Equals(t.Name, simpleName, StringComparison.OrdinalIgnoreCase))
            .Select(SymbolNames.FullName)
            .Order(StringComparer.Ordinal)
            .ToList();

        var message = $"Class '{className}' was not found in project '{compilation.AssemblyName}'.";
        if (suggestions.Count > 0)
        {
            message += $" Did you mean: {string.Join(", ", suggestions)}?";
        }
        else
        {
            message += " Use the full name, for example 'MyApp.Billing.InvoiceCalculator' (nested types: 'Outer+Inner').";
        }

        throw new AmberAnalysisException(message);
    }

    /// <summary>Public, ordinary, non-abstract methods declared by the class itself, in source order.</summary>
    public static IReadOnlyList<IMethodSymbol> ResolveMethods(INamedTypeSymbol type, string? methodName)
    {
        var methods = type.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(m => m.MethodKind == MethodKind.Ordinary
                && m.DeclaredAccessibility == Accessibility.Public
                && !m.IsAbstract
                && !m.IsImplicitlyDeclared)
            .OrderBy(m => m.Locations.FirstOrDefault()?.SourceSpan.Start ?? int.MaxValue)
            .ToList();

        if (methods.Count == 0)
        {
            throw new AmberAnalysisException($"Class '{SymbolNames.FullName(type)}' has no public methods to test.");
        }

        if (methodName is null)
        {
            return methods;
        }

        var selected = methods.Where(m => m.Name == methodName).ToList();
        if (selected.Count == 0)
        {
            var available = string.Join(", ", methods.Select(m => m.Name).Distinct());
            throw new AmberAnalysisException(
                $"Class '{SymbolNames.FullName(type)}' has no public method '{methodName}'. Available: {available}.");
        }

        return selected;
    }

    private static bool IsDeclaredIn(INamedTypeSymbol type, Compilation compilation) =>
        type.Locations.Any(l => l.IsInSource && compilation.ContainsSyntaxTree(l.SourceTree!));

    private static IEnumerable<INamedTypeSymbol> AllSourceTypes(INamespaceSymbol ns)
    {
        foreach (var type in ns.GetTypeMembers())
        {
            yield return type;
            foreach (var nested in Nested(type))
            {
                yield return nested;
            }
        }

        foreach (var child in ns.GetNamespaceMembers())
        {
            foreach (var type in AllSourceTypes(child))
            {
                yield return type;
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol type)
    {
        foreach (var nested in type.GetTypeMembers())
        {
            yield return nested;
            foreach (var deeper in Nested(nested))
            {
                yield return deeper;
            }
        }
    }
}
