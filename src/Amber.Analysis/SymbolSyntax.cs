using Microsoft.CodeAnalysis;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace Amber.Analysis;

/// <summary>Where a symbol's code lives in its declaration, which differs between C# and Visual Basic.</summary>
internal static class SymbolSyntax
{
    /// <summary>
    /// The whole declaration, from the node a symbol's <see cref="ISymbol.DeclaringSyntaxReferences"/> point to.
    /// In C# that node already is the whole declaration. In Visual Basic it is only the header (the <c>Sub</c>,
    /// <c>Function</c>, <c>Property</c> or <c>Class</c> statement), and the body is in the parent block. A header
    /// without a block of its own, such as an auto-implemented property, stays as it is.
    /// </summary>
    public static SyntaxNode Block(SyntaxNode declaration) => declaration.Parent switch
    {
        VB.MethodBlockBaseSyntax block when block.BlockStatement == declaration => block,
        VB.PropertyBlockSyntax block when block.PropertyStatement == declaration => block,
        VB.EventBlockSyntax block when block.EventStatement == declaration => block,
        VB.TypeBlockSyntax block when block.BlockStatement == declaration => block,
        VB.EnumBlockSyntax block when block.EnumStatement == declaration => block,
        _ => declaration,
    };

    /// <summary>The parts of a member's declaration that run when the member does.</summary>
    public static IEnumerable<SyntaxNode> Code(ISymbol symbol, SyntaxNode declaration) =>
        (symbol, declaration) switch
        {
            // A C# primary constructor is declared by its type: its own code is only the call to the base
            // constructor. The rest of the type (methods, initializers) is not part of it.
            (IMethodSymbol { MethodKind: MethodKind.Constructor }, CS.TypeDeclarationSyntax type) =>
                type.BaseList?.Types.OfType<CS.PrimaryConstructorBaseTypeSyntax>() ?? Enumerable.Empty<SyntaxNode>(),
            _ => [Block(declaration)],
        };

    /// <summary>
    /// The initializer of a field or property declaration, if it has one: <c>= value</c> in both languages,
    /// or <c>As New T()</c> in Visual Basic.
    /// </summary>
    public static SyntaxNode? Initializer(SyntaxNode declaration) => declaration switch
    {
        CS.VariableDeclaratorSyntax variable => variable.Initializer,
        CS.PropertyDeclarationSyntax property => property.Initializer,
        VB.ModifiedIdentifierSyntax { Parent: VB.VariableDeclaratorSyntax variable } =>
            (SyntaxNode?)variable.Initializer ?? variable.AsClause as VB.AsNewClauseSyntax,
        VB.PropertyStatementSyntax property => (SyntaxNode?)property.Initializer ?? property.AsClause as VB.AsNewClauseSyntax,
        _ => null,
    };

    /// <summary>
    /// The name a member access or call is written with (<c>Now</c> in <c>DateTime.Now</c>), so a finding points
    /// to the line of the name even when a call chain spans several lines.
    /// </summary>
    public static SyntaxNode MemberName(SyntaxNode syntax) => syntax switch
    {
        CS.InvocationExpressionSyntax invocation => MemberName(invocation.Expression),
        CS.MemberAccessExpressionSyntax access => access.Name,
        CS.MemberBindingExpressionSyntax binding => binding.Name,
        VB.InvocationExpressionSyntax { Expression: { } expression } => MemberName(expression),
        VB.MemberAccessExpressionSyntax access => access.Name,
        _ => syntax,
    };

    /// <summary>How a constructor calls another one: <c>this</c>/<c>base</c> in C#, <c>Me.New</c>/<c>MyBase.New</c> in Visual Basic.</summary>
    public static string ChainedConstructor(SyntaxNode syntax, string language) => syntax switch
    {
        CS.ConstructorInitializerSyntax initializer => initializer.ThisOrBaseKeyword.Text,
        VB.InvocationExpressionSyntax { Expression: VB.MemberAccessExpressionSyntax { Expression: { } receiver } } => $"{receiver}.New",
        _ => language == LanguageNames.VisualBasic ? "MyBase.New" : "base",
    };
}
