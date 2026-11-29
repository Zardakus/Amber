using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Analysis.Context;

/// <summary>
/// Renders the target class as C# source where only the selected methods keep their bodies.
/// Every other method, constructor and accessor is reduced to its signature, which keeps the prompt small
/// while still telling the model what it can call and construct.
/// </summary>
internal static class ClassSkeletonRenderer
{
    public static string Render(INamedTypeSymbol type, IReadOnlyCollection<IMethodSymbol> keepBodies)
    {
        var keep = keepBodies
            .SelectMany(m => m.DeclaringSyntaxReferences)
            .Select(r => r.GetSyntax())
            .ToHashSet();

        var parts = new List<string>();
        foreach (var reference in type.DeclaringSyntaxReferences.OrderBy(r => r.SyntaxTree.FilePath, StringComparer.Ordinal))
        {
            if (reference.GetSyntax() is not TypeDeclarationSyntax declaration)
            {
                continue;
            }

            var stripped = (TypeDeclarationSyntax)new BodyStripper(keep).Visit(declaration);
            var usings = declaration.SyntaxTree.GetCompilationUnitRoot().Usings
                .Select(u => u.NormalizeWhitespace().ToFullString());

            var header = string.Join('\n', usings);
            if (!type.ContainingNamespace.IsGlobalNamespace)
            {
                header += (header.Length > 0 ? "\n\n" : string.Empty) + $"namespace {type.ContainingNamespace.ToDisplayString()};";
            }

            parts.Add(header + "\n\n" + stripped.NormalizeWhitespace(eol: "\n").ToFullString());
        }

        return string.Join("\n\n", parts) + "\n";
    }

    private sealed class BodyStripper(HashSet<SyntaxNode> keep) : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node) =>
            keep.Contains(node)
                ? node
                : node.WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semicolon());

        public override SyntaxNode? VisitConstructorDeclaration(ConstructorDeclarationSyntax node) =>
            node.WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semicolon());

        public override SyntaxNode? VisitDestructorDeclaration(DestructorDeclarationSyntax node) => null;

        public override SyntaxNode? VisitOperatorDeclaration(OperatorDeclarationSyntax node) =>
            node.WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semicolon());

        public override SyntaxNode? VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax node) =>
            node.WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semicolon());

        public override SyntaxNode? VisitPropertyDeclaration(PropertyDeclarationSyntax node)
        {
            if (node.ExpressionBody is not null)
            {
                // `int X => expr;` becomes `int X { get; }`
                return node
                    .WithExpressionBody(null)
                    .WithSemicolonToken(default)
                    .WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.SingletonList(
                        SyntaxFactory.AccessorDeclaration(SyntaxKind.GetAccessorDeclaration).WithSemicolonToken(Semicolon()))));
            }

            return base.VisitPropertyDeclaration(node);
        }

        public override SyntaxNode? VisitIndexerDeclaration(IndexerDeclarationSyntax node)
        {
            if (node.ExpressionBody is not null)
            {
                return node
                    .WithExpressionBody(null)
                    .WithSemicolonToken(default)
                    .WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.SingletonList(
                        SyntaxFactory.AccessorDeclaration(SyntaxKind.GetAccessorDeclaration).WithSemicolonToken(Semicolon()))));
            }

            return base.VisitIndexerDeclaration(node);
        }

        public override SyntaxNode? VisitAccessorDeclaration(AccessorDeclarationSyntax node) =>
            node.Body is null && node.ExpressionBody is null
                ? node
                : node.WithBody(null).WithExpressionBody(null).WithSemicolonToken(Semicolon());

        private static SyntaxToken Semicolon() => SyntaxFactory.Token(SyntaxKind.SemicolonToken);
    }
}
