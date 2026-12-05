using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Verification.Fixing;

/// <summary>Why a test is being sent back to the LLM, which decides what the fix may change.</summary>
public enum FixReason
{
    /// <summary>The test does not compile: any change is allowed, as long as the name stays.</summary>
    Compile,

    /// <summary>The test runs but disagrees with the code: only the Assert section may change (see <see cref="ArrangeActGuard"/>).</summary>
    Behavior,
}

public sealed record FixOutcome(string Source, IReadOnlyList<string> Applied, IReadOnlyDictionary<string, string> Rejected);

/// <summary>Replaces test methods with the LLM's corrected versions, enforcing the guard for behavior fixes.</summary>
public static class FixApplier
{
    /// <param name="source">The current test file.</param>
    /// <param name="requested">The tests that were sent for fixing, and why.</param>
    /// <param name="replyCode">The code the LLM returned: a class with the corrected methods, or just the methods.</param>
    public static FixOutcome Apply(string source, IReadOnlyDictionary<string, FixReason> requested, string replyCode)
    {
        var proposed = ParseMethods(replyCode)
            .Where(m => requested.ContainsKey(m.Identifier.Text))
            .GroupBy(m => m.Identifier.Text)
            .ToDictionary(g => g.Key, g => g.First());

        var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        var applied = new List<string>();
        var rejected = new Dictionary<string, string>(StringComparer.Ordinal);
        var replacements = new Dictionary<SyntaxNode, SyntaxNode>();

        foreach (var (name, reason) in requested)
        {
            var original = root.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == name);
            if (original is null)
            {
                continue;
            }

            if (!proposed.TryGetValue(name, out var fixedMethod))
            {
                rejected[name] = "the fix did not include this test";
                continue;
            }

            if (reason == FixReason.Behavior && ArrangeActGuard.Check(original, fixedMethod) is { Accepted: false } verdict)
            {
                rejected[name] = $"guard: {verdict.Reason}";
                continue;
            }

            replacements[original] = fixedMethod.WithTriviaFrom(original);
            applied.Add(name);
        }

        var updated = root.ReplaceNodes(replacements.Keys, (node, _) => replacements[node]);
        return new FixOutcome(updated.ToFullString(), applied, rejected);
    }

    /// <summary>The test method's current source, to show the LLM what it is fixing.</summary>
    public static string? MethodSource(string source, string name) =>
        CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.Text == name)?
            .ToFullString().Trim('\n', '\r');

    private static IEnumerable<MethodDeclarationSyntax> ParseMethods(string code)
    {
        var root = CSharpSyntaxTree.ParseText(code).GetCompilationUnitRoot();
        var methods = root.DescendantNodes().OfType<MethodDeclarationSyntax>().ToList();
        if (methods.Count > 0)
        {
            return methods;
        }

        // Bare methods without a class around them: give them one so they parse as members.
        return CSharpSyntaxTree.ParseText($"class __Fix\n{{\n{code}\n}}\n").GetCompilationUnitRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>();
    }
}
