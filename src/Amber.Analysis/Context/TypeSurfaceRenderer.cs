using System.Text;
using Microsoft.CodeAnalysis;

namespace Amber.Analysis.Context;

/// <summary>
/// Renders what a test needs to know to build or mock a type, without any method bodies:
/// public constructors and settable properties for classes, every member for interfaces, values for enums.
/// </summary>
internal static class TypeSurfaceRenderer
{
    public static TypeSurface Render(INamedTypeSymbol type)
    {
        var builder = new StringBuilder();
        if (!type.ContainingNamespace.IsGlobalNamespace)
        {
            builder.Append("// namespace ").Append(type.ContainingNamespace.ToDisplayString()).Append('\n');
        }

        var kind = type.TypeKind switch
        {
            TypeKind.Enum => RenderEnum(type, builder),
            TypeKind.Interface => RenderInterface(type, builder),
            TypeKind.Delegate => RenderDelegate(type, builder),
            _ => RenderConstructible(type, builder),
        };

        return new TypeSurface(SymbolNames.FullName(type), kind, builder.ToString());
    }

    private static string RenderEnum(INamedTypeSymbol type, StringBuilder builder)
    {
        builder.Append("public enum ").Append(type.Name).Append('\n').Append("{\n");
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue))
        {
            builder.Append("    ").Append(field.Name).Append(" = ").Append(field.ConstantValue).Append(",\n");
        }

        builder.Append("}\n");
        return "enum";
    }

    private static string RenderInterface(INamedTypeSymbol type, StringBuilder builder)
    {
        builder.Append("public interface ").Append(type.ToDisplayString(SymbolNames.ShortType)).Append('\n').Append("{\n");
        foreach (var member in type.GetMembers().Where(m => !m.IsImplicitlyDeclared && IsInterfaceMember(m)))
        {
            builder.Append("    ").Append(member.ToDisplayString(SymbolNames.Signature)).Append(member is IPropertySymbol ? "\n" : ";\n");
        }

        builder.Append("}\n");
        return "interface";
    }

    private static string RenderDelegate(INamedTypeSymbol type, StringBuilder builder)
    {
        var invoke = type.DelegateInvokeMethod!;
        builder.Append("public delegate ")
            .Append(invoke.ReturnType.ToDisplayString(SymbolNames.ShortType)).Append(' ')
            .Append(type.Name).Append('(')
            .Append(string.Join(", ", invoke.Parameters.Select(p => $"{p.Type.ToDisplayString(SymbolNames.ShortType)} {p.Name}")))
            .Append(");\n");
        return "delegate";
    }

    private static string RenderConstructible(INamedTypeSymbol type, StringBuilder builder)
    {
        var kind = (type.TypeKind, type.IsRecord) switch
        {
            (TypeKind.Struct, true) => "record struct",
            (TypeKind.Struct, false) => "struct",
            (_, true) => "record",
            _ => "class",
        };

        var modifiers = type.IsStatic ? "static " : type.IsAbstract ? "abstract " : string.Empty;
        builder.Append("public ").Append(modifiers).Append(kind).Append(' ')
            .Append(type.ToDisplayString(SymbolNames.ShortType));
        if (type.BaseType is { SpecialType: not SpecialType.System_Object and not SpecialType.System_ValueType } baseType)
        {
            builder.Append(" : ").Append(baseType.ToDisplayString(SymbolNames.ShortType));
        }

        builder.Append('\n').Append("{\n");

        foreach (var constructor in type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public))
        {
            var parameters = string.Join(", ", constructor.Parameters.Select(p => $"{p.Type.ToDisplayString(SymbolNames.ShortType)} {p.Name}"));
            builder.Append("    public ").Append(type.Name).Append('(').Append(parameters).Append(");\n");
        }

        foreach (var member in type.GetMembers())
        {
            switch (member)
            {
                case IPropertySymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsIndexer: false } property:
                    builder.Append("    ").Append(RenderProperty(property)).Append('\n');
                    break;
                case IFieldSymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsImplicitlyDeclared: false } field:
                    builder.Append("    public ")
                        .Append(field.IsReadOnly ? "readonly " : string.Empty)
                        .Append(field.Type.ToDisplayString(SymbolNames.ShortType)).Append(' ')
                        .Append(field.Name).Append(";\n");
                    break;
            }
        }

        builder.Append("}\n");
        return kind;
    }

    /// <summary>Only the accessors a test can use: <c>{ get; }</c>, <c>{ get; set; }</c>, <c>{ get; init; }</c>.</summary>
    private static string RenderProperty(IPropertySymbol property)
    {
        var accessors = new List<string>();
        if (property.GetMethod is { DeclaredAccessibility: Accessibility.Public })
        {
            accessors.Add("get;");
        }

        if (property.SetMethod is { DeclaredAccessibility: Accessibility.Public } setter)
        {
            accessors.Add(setter.IsInitOnly ? "init;" : "set;");
        }

        var required = property.IsRequired ? "required " : string.Empty;
        return $"public {required}{property.Type.ToDisplayString(SymbolNames.ShortType)} {property.Name} {{ {string.Join(' ', accessors)} }}";
    }

    private static bool IsInterfaceMember(ISymbol member) =>
        member is IPropertySymbol or IEventSymbol
        || member is IMethodSymbol { MethodKind: MethodKind.Ordinary };
}
