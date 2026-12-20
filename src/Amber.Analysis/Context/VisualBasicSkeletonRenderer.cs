using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace Amber.Analysis.Context;

/// <summary>
/// The Visual Basic counterpart of <see cref="ClassSkeletonRenderer"/>: the target class or module as Visual Basic
/// source where only the selected methods keep their bodies. Every other member is reduced to its declaration line
/// (<c>Public Function X() As Integer</c>), as in an interface. The namespace is the full one, with the project's root
/// namespace that the source leaves out, and the <c>Option</c> settings in force come first, because they change
/// what the code does (<c>Option Strict Off</c> allows late binding and implicit narrowing, <c>Option Compare Text</c>
/// compares strings ignoring case).
/// </summary>
/// <remarks>
/// The class keeps the source's own layout and comments. Roslyn's whitespace normalizer can't be used as in C#: it
/// indents everything after a declaration line that has no <c>End</c> line, as if it were still open.
/// </remarks>
internal static class VisualBasicSkeletonRenderer
{
    public static string Render(INamedTypeSymbol type, IReadOnlyCollection<IMethodSymbol> keepBodies, CompilationOptions? options)
    {
        var keep = keepBodies
            .SelectMany(m => m.DeclaringSyntaxReferences)
            .Select(r => r.GetSyntax())
            .ToHashSet();

        var parts = new List<string>();
        foreach (var reference in type.DeclaringSyntaxReferences.OrderBy(r => r.SyntaxTree.FilePath, StringComparer.Ordinal))
        {
            if (SymbolSyntax.Block(reference.GetSyntax()) is not TypeBlockSyntax declaration
                || declaration.SyntaxTree.GetRoot() is not CompilationUnitSyntax file)
            {
                continue;
            }

            var header = new List<string>
            {
                string.Join('\n', Options(options as VisualBasicCompilationOptions, file)),
            };
            if (file.Imports.Count > 0)
            {
                header.Add(string.Join('\n', file.Imports.Select(i => i.WithoutTrivia().ToString())));
            }

            var indentation = declaration.BlockStatement.GetLeadingTrivia().LastOrDefault(t => t.IsKind(SyntaxKind.WhitespaceTrivia)).ToString();
            var lines = Dedent(new BodyStripper(keep).Visit(declaration).ToFullString(), indentation);
            var body = type.ContainingNamespace.IsGlobalNamespace
                ? string.Join('\n', lines)
                : $"Namespace {type.ContainingNamespace.ToDisplayString()}\n\n{string.Join('\n', lines.Select(l => l.Length == 0 ? l : "    " + l))}\n\nEnd Namespace";

            parts.Add(string.Join("\n\n", header) + "\n\n" + body);
        }

        return string.Join("\n\n", parts) + "\n";
    }

    /// <summary>The declaration's lines without the indentation it had in its file, and without blank lines around it.</summary>
    private static List<string> Dedent(string text, string indentation)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Select(l => l.TrimEnd())
            .Select(l => indentation.Length > 0 && l.StartsWith(indentation, StringComparison.Ordinal) ? l[indentation.Length..] : l)
            .SkipWhile(l => l.Length == 0)
            .ToList();
        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    /// <summary>The project's <c>Option Strict</c>, <c>Option Infer</c> and <c>Option Compare</c>, unless the file sets its own.</summary>
    private static IEnumerable<string> Options(VisualBasicCompilationOptions? project, CompilationUnitSyntax file)
    {
        var declared = file.Options
            .GroupBy(o => o.NameKeyword.Kind())
            .ToDictionary(g => g.Key, g => g.Last().WithoutTrivia().ToString());
        var defaults = new[]
        {
            (SyntaxKind.StrictKeyword, project?.OptionStrict == OptionStrict.On ? "Option Strict On" : "Option Strict Off"),
            (SyntaxKind.InferKeyword, project?.OptionInfer == false ? "Option Infer Off" : "Option Infer On"),
            (SyntaxKind.CompareKeyword, project?.OptionCompareText == true ? "Option Compare Text" : "Option Compare Binary"),
        };

        return defaults.Select(d => declared.GetValueOrDefault(d.Item1, d.Item2));
    }

    private sealed class BodyStripper(HashSet<SyntaxNode> keep) : VisualBasicSyntaxRewriter
    {
        public override SyntaxNode? VisitMethodBlock(MethodBlockSyntax node) =>
            keep.Contains(node.BlockStatement) ? node : node.BlockStatement;

        public override SyntaxNode? VisitConstructorBlock(ConstructorBlockSyntax node) => node.BlockStatement;

        public override SyntaxNode? VisitOperatorBlock(OperatorBlockSyntax node) => node.BlockStatement;

        /// <summary><c>Public Property Nome As String</c>, without its <c>Get</c> and <c>Set</c> blocks; <c>ReadOnly</c> and <c>WriteOnly</c> say which exist.</summary>
        public override SyntaxNode? VisitPropertyBlock(PropertyBlockSyntax node) => node.PropertyStatement;

        public override SyntaxNode? VisitEventBlock(EventBlockSyntax node) => node.EventStatement;
    }
}
