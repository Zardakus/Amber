using Microsoft.CodeAnalysis;

namespace Amber.Analysis;

internal static class SymbolNames
{
    /// <summary><c>System.IO.File</c>, <c>Outer.Inner</c>: namespace and containing types, no generics, no <c>global::</c>.</summary>
    private static readonly SymbolDisplayFormat s_fullName = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.None);

    /// <summary>Short, readable type names with C# keywords: <c>IList&lt;Funcionario&gt;</c>, <c>decimal</c>.</summary>
    public static readonly SymbolDisplayFormat ShortType = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>A member signature as a C# declaration: <c>public static bool EhValido(string cpf)</c>.</summary>
    public static readonly SymbolDisplayFormat Signature = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters
            | SymbolDisplayGenericsOptions.IncludeTypeConstraints,
        memberOptions: SymbolDisplayMemberOptions.IncludeAccessibility
            | SymbolDisplayMemberOptions.IncludeModifiers
            | SymbolDisplayMemberOptions.IncludeType
            | SymbolDisplayMemberOptions.IncludeParameters
            | SymbolDisplayMemberOptions.IncludeConstantValue
            | SymbolDisplayMemberOptions.IncludeRef,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType
            | SymbolDisplayParameterOptions.IncludeName
            | SymbolDisplayParameterOptions.IncludeParamsRefOut
            | SymbolDisplayParameterOptions.IncludeDefaultValue
            | SymbolDisplayParameterOptions.IncludeExtensionThis,
        propertyStyle: SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
        kindOptions: SymbolDisplayKindOptions.None,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    /// A member signature as a Visual Basic declaration: <c>Public Function EhValido(cpf As String) As Boolean</c>.
    /// Visual Basic needs the member keyword (<c>Sub</c>, <c>Function</c>, <c>Property</c>) that C# doesn't have, and
    /// shows optional parameters in brackets, as Visual Studio does: <c>[casas As Integer = 2]</c>.
    /// </summary>
    private static readonly SymbolDisplayFormat s_visualBasicSignature = Signature
        .WithKindOptions(SymbolDisplayKindOptions.IncludeMemberKeyword)
        .AddParameterOptions(SymbolDisplayParameterOptions.IncludeOptionalBrackets);

    /// <summary>The member's signature in its own language.</summary>
    public static string SignatureOf(ISymbol member) =>
        member.ToDisplayString(member.Language == LanguageNames.VisualBasic ? s_visualBasicSignature : Signature);

    public static string FullName(ITypeSymbol type) => type.OriginalDefinition.ToDisplayString(s_fullName);

    /// <summary><c>DateTime.Now</c>, <c>File.WriteAllText</c>: the member with its containing type.</summary>
    public static string MemberWithType(ISymbol member) =>
        member.ContainingType is { } type
            ? $"{type.OriginalDefinition.ToDisplayString(ShortType)}.{member.Name}"
            : member.Name;
}
