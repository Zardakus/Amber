using System.Text;
using Microsoft.CodeAnalysis;
using CSharpDisplay = Microsoft.CodeAnalysis.CSharp.SymbolDisplay;

namespace Amber.Analysis.Context;

/// <summary>
/// Renders what a test needs to know to build or mock a type, without any method bodies:
/// public constructors and settable properties for classes, every member for interfaces, values for enums.
/// Always in C#, the language of the tests, also for a type written in Visual Basic (see <see cref="CSharpApiRenderer"/>).
/// </summary>
internal static class TypeSurfaceRenderer
{
    public static TypeSurface Render(INamedTypeSymbol type)
    {
        var builder = new StringBuilder();
        if (!type.ContainingNamespace.IsGlobalNamespace)
        {
            builder.Append("// namespace ").Append(CSharpDisplay.ToDisplayString(type.ContainingNamespace)).Append('\n');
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
        builder.Append("public interface ").Append(CSharpApiRenderer.Type(type)).Append('\n').Append("{\n");
        foreach (var member in type.GetMembers().Where(m => !m.IsImplicitlyDeclared && IsInterfaceMember(m)))
        {
            if (member is IPropertySymbol property && CSharpApiRenderer.HasAccessorMethodsOnly(property))
            {
                // A Visual Basic property with parameters: C# implements and configures its accessor methods.
                foreach (var accessor in new[] { property.GetMethod, property.SetMethod }.OfType<IMethodSymbol>())
                {
                    builder.Append("    ").Append(CSharpApiRenderer.AccessorMethod(accessor)).Append(";\n");
                }

                continue;
            }

            builder.Append("    ").Append(CSharpApiRenderer.Signature(member)).Append(member is IPropertySymbol ? "\n" : ";\n");
        }

        builder.Append("}\n");
        return "interface";
    }

    private static string RenderDelegate(INamedTypeSymbol type, StringBuilder builder)
    {
        var invoke = type.DelegateInvokeMethod!;
        builder.Append("public delegate ")
            .Append(CSharpApiRenderer.Type(invoke.ReturnType)).Append(' ')
            .Append(type.Name).Append('(')
            .Append(string.Join(", ", invoke.Parameters.Select(p => $"{CSharpApiRenderer.Type(p.Type)} {p.Name}")))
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

        // A Visual Basic module is a static class to C#, although Roslyn doesn't report it as static.
        var modifiers = type.IsStatic || type.TypeKind == TypeKind.Module ? "static " : type.IsAbstract ? "abstract " : string.Empty;
        builder.Append("public ").Append(modifiers).Append(kind).Append(' ')
            .Append(CSharpApiRenderer.Type(type));
        if (type.BaseType is { SpecialType: not SpecialType.System_Object and not SpecialType.System_ValueType } baseType)
        {
            builder.Append(" : ").Append(CSharpApiRenderer.Type(baseType));
        }

        builder.Append('\n').Append("{\n");

        foreach (var constructor in type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public))
        {
            var parameters = string.Join(", ", constructor.Parameters.Select(p => $"{CSharpApiRenderer.Type(p.Type)} {p.Name}"));
            builder.Append("    public ").Append(type.Name).Append('(').Append(parameters).Append(");\n");
        }

        foreach (var member in type.GetMembers())
        {
            switch (member)
            {
                // A Visual Basic property with parameters is no property to C#, and nothing a test sets to build the type.
                case IPropertySymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsIndexer: false, Parameters.IsEmpty: true } property:
                    builder.Append("    ").Append(RenderProperty(property)).Append('\n');
                    break;
                case IFieldSymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsImplicitlyDeclared: false } field:
                    builder.Append("    public ")
                        .Append(field.IsReadOnly ? "readonly " : string.Empty)
                        .Append(CSharpApiRenderer.Type(field.Type)).Append(' ')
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
        var required = property.IsRequired ? "required " : string.Empty;
        return $"public {required}{CSharpApiRenderer.Type(property.Type)} {property.Name} {{ {CSharpApiRenderer.Accessors(property)} }}";
    }

    private static bool IsInterfaceMember(ISymbol member) =>
        member is IPropertySymbol or IEventSymbol
        || member is IMethodSymbol { MethodKind: MethodKind.Ordinary };
}
