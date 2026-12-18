using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using CSharpDisplay = Microsoft.CodeAnalysis.CSharp.SymbolDisplay;

namespace Amber.Analysis.Context;

/// <summary>
/// Renders symbols as C# declarations, whatever language they were written in. The tests are always C#, so a
/// Visual Basic class is shown the way C# sees it: a <c>Module</c> as a <c>static class</c>, <c>ByRef</c> as
/// <c>ref</c>, <c>Date</c> as <c>DateTime</c>, a <c>Default</c> property as an indexer, and a property with
/// parameters as its <c>get_</c>/<c>set_</c> methods, the only way C# can use it (CS1545). For a C# symbol the
/// output is what <see cref="ISymbol.ToDisplayString"/> already gives.
/// </summary>
internal static class CSharpApiRenderer
{
    /// <summary>A parameter as C# declares it: <c>ref decimal total</c>, <c>int casas = 2</c>.</summary>
    private static readonly SymbolDisplayFormat s_parameter = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType
            | SymbolDisplayParameterOptions.IncludeName
            | SymbolDisplayParameterOptions.IncludeParamsRefOut
            | SymbolDisplayParameterOptions.IncludeDefaultValue
            | SymbolDisplayParameterOptions.IncludeExtensionThis,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>A type name with C# keywords and generics: <c>IList&lt;Funcionario&gt;</c>, <c>DateTime</c>, <c>int</c>.</summary>
    public static string Type(ITypeSymbol type) => CSharpDisplay.ToDisplayString(type, SymbolNames.ShortType);

    /// <summary>A member's C# signature, as <see cref="SymbolNames.Signature"/> formats it.</summary>
    public static string Signature(ISymbol member) => CSharpDisplay.ToDisplayString(member, SymbolNames.Signature);

    /// <summary>
    /// A property with parameters that is not an indexer: only Visual Basic declares them (<c>Nome(i)</c>, not
    /// <c>Default</c>). C# sees no property, only the accessor methods.
    /// </summary>
    public static bool HasAccessorMethodsOnly(IPropertySymbol property) => property is { IsIndexer: false, Parameters.IsEmpty: false };

    /// <summary>
    /// The public API of a class or module as C# sees it, without bodies: what a test can construct, call, read and
    /// set. It starts with the namespace, which in Visual Basic includes the project's root namespace.
    /// </summary>
    public static string RenderClass(INamedTypeSymbol type)
    {
        var builder = new StringBuilder();
        if (!type.ContainingNamespace.IsGlobalNamespace)
        {
            builder.Append("namespace ").Append(CSharpDisplay.ToDisplayString(type.ContainingNamespace)).Append(";\n\n");
        }

        var isStatic = type.IsStatic || type.TypeKind == TypeKind.Module;
        builder.Append("public ").Append(isStatic ? "static " : type.IsAbstract ? "abstract " : type.IsSealed ? "sealed " : string.Empty)
            .Append(type.TypeKind == TypeKind.Struct ? "struct " : "class ")
            .Append(Type(type));

        var bases = new List<string>();
        if (type.BaseType is { SpecialType: not SpecialType.System_Object and not SpecialType.System_ValueType } baseType)
        {
            bases.Add(Type(baseType));
        }

        bases.AddRange(type.Interfaces.Select(Type));
        if (bases.Count > 0)
        {
            builder.Append(" : ").Append(string.Join(", ", bases));
        }

        builder.Append("\n{\n");
        foreach (var line in Members(type, isStatic))
        {
            builder.Append("    ").Append(line).Append('\n');
        }

        builder.Append("}\n");
        return builder.ToString();
    }

    private static IEnumerable<string> Members(INamedTypeSymbol type, bool isStatic)
    {
        if (!isStatic)
        {
            // Implicit constructors too: a Visual Basic class without Sub New still has a public parameterless one.
            foreach (var constructor in type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public))
            {
                yield return $"public {type.Name}({Parameters(constructor.Parameters)});" + OptionalDates(constructor.Parameters);
            }
        }

        foreach (var member in type.GetMembers())
        {
            if (member.DeclaredAccessibility != Accessibility.Public || member.IsImplicitlyDeclared)
            {
                continue;
            }

            switch (member)
            {
                case IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.UserDefinedOperator or MethodKind.Conversion } method:
                    yield return Signature(method) + ";" + OptionalDates(method.Parameters);
                    break;
                case IPropertySymbol property:
                    foreach (var line in Property(property))
                    {
                        yield return line;
                    }

                    break;
                case IEventSymbol @event:
                    if (@event.Type is INamedTypeSymbol { IsImplicitlyDeclared: true, DelegateInvokeMethod: { } invoke })
                    {
                        // `Event Changed(name As String)` declares its delegate type implicitly.
                        yield return $"public delegate {Type(invoke.ReturnType)} {@event.Type.Name}({Parameters(invoke.Parameters)});";
                    }

                    yield return $"public {Static(@event)}event {Type(@event.Type)} {@event.Name};";
                    break;
                case IFieldSymbol field:
                    yield return Signature(field) + ";";
                    break;
            }
        }
    }

    /// <summary>A property with only the accessors a test can use, or, for a property with parameters, its accessor methods.</summary>
    private static IEnumerable<string> Property(IPropertySymbol property)
    {
        if (HasAccessorMethodsOnly(property))
        {
            foreach (var accessor in new[] { property.GetMethod, property.SetMethod })
            {
                if (accessor is { DeclaredAccessibility: Accessibility.Public })
                {
                    yield return $"public {Static(property)}{AccessorMethod(accessor)};" + OptionalDates(accessor.Parameters);
                }
            }

            yield break;
        }

        var name = property.IsIndexer ? $"this[{Parameters(property.Parameters)}]" : property.Name;
        yield return $"public {Static(property)}{Type(property.Type)} {name} {{ {Accessors(property)} }}";
    }

    /// <summary>An accessor of a property with parameters as the method C# calls: <c>void set_Idade(int indice, int value)</c>.</summary>
    public static string AccessorMethod(IMethodSymbol accessor) =>
        $"{Type(accessor.ReturnType)} {accessor.Name}({Parameters(accessor.Parameters)})";

    /// <summary>Only the accessors a test can use: <c>get;</c>, <c>get; set;</c>, <c>get; init;</c>.</summary>
    public static string Accessors(IPropertySymbol property)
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

        return string.Join(' ', accessors);
    }

    private static string Static(ISymbol member) => member.IsStatic ? "static " : string.Empty;

    private static string Parameters(IEnumerable<IParameterSymbol> parameters) =>
        string.Join(", ", parameters.Select(p => CSharpDisplay.ToDisplayString(p, s_parameter)));

    /// <summary>
    /// C# has no literal for a <c>DateTime</c>, so the display drops the default of a Visual Basic
    /// <c>Optional d As Date = #1/1/2020#</c> and the parameter looks required. C# can still leave it out.
    /// </summary>
    private static string OptionalDates(IEnumerable<IParameterSymbol> parameters)
    {
        var dates = parameters
            .Where(p => p is { IsOptional: true, HasExplicitDefaultValue: true, ExplicitDefaultValue: DateTime })
            .Select(p => $"{p.Name} = {DateTimeLiteral((DateTime)p.ExplicitDefaultValue!)}")
            .ToList();
        return dates.Count == 0 ? string.Empty : $" // optional: {string.Join(", ", dates)}";
    }

    private static string DateTimeLiteral(DateTime value) =>
        value.TimeOfDay == TimeSpan.Zero
            ? string.Create(CultureInfo.InvariantCulture, $"new DateTime({value.Year}, {value.Month}, {value.Day})")
            : string.Create(CultureInfo.InvariantCulture, $"new DateTime({value.Year}, {value.Month}, {value.Day}, {value.Hour}, {value.Minute}, {value.Second})");
}
