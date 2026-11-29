using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Verification;

/// <summary>Syntax-level edits on generated test files: renaming, pruning broken tests and merging batches.</summary>
public static class TestFileEditor
{
    public static IReadOnlyList<string> TestMethods(string source) =>
        Facts(Parse(source)).Select(m => m.Identifier.Text).ToList();

    /// <summary>Renames the (first) test class, so batches can live side by side in one sandbox project.</summary>
    public static string RenameClass(string source, string newName)
    {
        var root = Parse(source);
        var testClass = root.DescendantNodes().OfType<ClassDeclarationSyntax>().First();
        return root.ReplaceNode(testClass, testClass.WithIdentifier(SyntaxFactory.Identifier(newName))).ToFullString();
    }

    /// <summary>
    /// Maps compiler errors (1-based lines) to what can be removed: the test methods that contain them,
    /// and <c>using</c> directives that don't resolve. Anything else is reported as unfixable.
    /// </summary>
    public static ErrorLocations Locate(string source, IEnumerable<(int Line, int Column)> errors)
    {
        var root = Parse(source);
        var text = root.SyntaxTree.GetText();
        var methods = new HashSet<string>(StringComparer.Ordinal);
        var usings = new HashSet<int>();
        var unfixable = false;

        foreach (var (line, column) in errors.Distinct())
        {
            if (line < 1 || line > text.Lines.Count)
            {
                unfixable = true;
                continue;
            }

            var lineSpan = text.Lines[line - 1].Span;
            var position = Math.Min(lineSpan.Start + Math.Max(column - 1, 0), Math.Max(lineSpan.End - 1, lineSpan.Start));
            var token = root.FindToken(position);
            var method = token.Parent?.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            var usingDirective = token.Parent?.AncestorsAndSelf().OfType<UsingDirectiveSyntax>().FirstOrDefault();

            if (method is not null)
            {
                methods.Add(method.Identifier.Text);
            }
            else if (usingDirective is not null)
            {
                usings.Add(line);
            }
            else
            {
                unfixable = true;
            }
        }

        return new ErrorLocations(methods, usings, unfixable);
    }

    public static string RemoveMethods(string source, IReadOnlyCollection<string> names)
    {
        var root = Parse(source);
        var doomed = root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => names.Contains(m.Identifier.Text));
        return root.RemoveNodes(doomed, SyntaxRemoveOptions.KeepNoTrivia)!.ToFullString();
    }

    public static string RemoveUsingsOnLines(string source, IReadOnlyCollection<int> lines)
    {
        var root = Parse(source);
        var text = root.SyntaxTree.GetText();
        var doomed = root.Usings.Where(u => lines.Contains(text.Lines.GetLineFromPosition(u.SpanStart).LineNumber + 1));
        return root.RemoveNodes(doomed, SyntaxRemoveOptions.KeepNoTrivia)!.ToFullString();
    }

    /// <summary>Adds methods (given as source text) at the end of the test class.</summary>
    public static string AddMethods(string source, IEnumerable<string> methodSources)
    {
        var root = Parse(source);
        var testClass = root.DescendantNodes().OfType<ClassDeclarationSyntax>().First();
        var members = methodSources
            .Select(text => SyntaxFactory.ParseMemberDeclaration(text + "\n"))
            .OfType<MemberDeclarationSyntax>()
            .Select(member => member.WithLeadingTrivia(SyntaxFactory.EndOfLine("\n"), SyntaxFactory.Whitespace("    ")));
        return root.ReplaceNode(testClass, testClass.AddMembers([.. members])).ToFullString();
    }

    /// <summary>Keeps only the named test methods of a file (and nothing else from the class body).</summary>
    public static string KeepOnly(string source, IReadOnlyCollection<string> keep) =>
        RemoveMethods(source, TestMethods(source).Where(m => !keep.Contains(m)).ToList());

    /// <summary>
    /// Merges the test methods of several batch files into one file with one class.
    /// Usings are combined; a method name that appears twice gets a numeric suffix.
    /// Each method keeps its own formatting (blank lines between Arrange, Act and Assert),
    /// re-indented to the class level.
    /// </summary>
    public static string Merge(IEnumerable<string> sources, string testNamespace, string className)
    {
        var usings = new SortedSet<string>(UsingComparer.Instance);
        var methods = new List<string>();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var source in sources)
        {
            var root = Parse(source);
            foreach (var directive in root.Usings)
            {
                usings.Add(directive.NormalizeWhitespace().ToFullString());
            }

            foreach (var method in Facts(root))
            {
                var name = method.Identifier.Text;
                for (var i = 2; !names.Add(name); i++)
                {
                    name = $"{method.Identifier.Text}_{i}";
                }

                var renamed = method.WithIdentifier(SyntaxFactory.Identifier(name).WithTriviaFrom(method.Identifier));
                methods.Add(Reindent(renamed.ToFullString(), "    "));
            }
        }

        var file = new StringBuilder();
        foreach (var directive in usings)
        {
            file.Append(directive).Append('\n');
        }

        file.Append('\n')
            .Append("namespace ").Append(testNamespace).Append(";\n\n")
            .Append("public class ").Append(className).Append('\n')
            .Append("{\n")
            .Append(string.Join("\n\n", methods)).Append('\n')
            .Append("}\n");
        return file.ToString();
    }

    /// <summary>Drops surrounding blank lines and shifts the block so its least-indented line starts at <paramref name="indent"/>.</summary>
    private static string Reindent(string block, string indent)
    {
        var lines = block.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Select(l => l.TrimEnd())
            .SkipWhile(string.IsNullOrWhiteSpace)
            .Reverse().SkipWhile(string.IsNullOrWhiteSpace).Reverse()
            .ToList();
        var common = lines.Where(l => l.Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
        return string.Join('\n', lines.Select(l => l.Length == 0 ? l : indent + l[common..]));
    }

    private static CompilationUnitSyntax Parse(string source) => CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();

    private static IEnumerable<MethodDeclarationSyntax> Facts(CompilationUnitSyntax root) =>
        root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Where(m => m.AttributeLists.SelectMany(l => l.Attributes).Any(a => a.Name.ToString() is "Fact" or "FactAttribute" or "Xunit.Fact" or "Xunit.FactAttribute"));

    /// <summary>System namespaces first, then alphabetical, like <c>dotnet_sort_system_directives_first</c>.</summary>
    private sealed class UsingComparer : IComparer<string>
    {
        public static readonly UsingComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            static bool IsSystem(string? u) => u is not null && (u.StartsWith("using System;", StringComparison.Ordinal) || u.StartsWith("using System.", StringComparison.Ordinal));
            var bySystem = IsSystem(y).CompareTo(IsSystem(x));
            return bySystem != 0 ? bySystem : string.CompareOrdinal(x, y);
        }
    }
}

/// <param name="Methods">Test methods that contain at least one error.</param>
/// <param name="UsingLines">Lines of <c>using</c> directives with errors.</param>
/// <param name="HasUnfixableErrors">Errors outside any test method or using directive (class level, syntax).</param>
public sealed record ErrorLocations(IReadOnlySet<string> Methods, IReadOnlySet<int> UsingLines, bool HasUnfixableErrors);
