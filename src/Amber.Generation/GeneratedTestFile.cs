using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Generation;

/// <summary>The test file an LLM returned, parsed with Roslyn.</summary>
public sealed partial record GeneratedTestFile(string Source, IReadOnlyList<string> TestMethods)
{
    /// <summary>
    /// Extracts the first C# code block of a reply and lists its <c>[Fact]</c> methods.
    /// Returns null with a reason when the reply has no usable code.
    /// </summary>
    public static GeneratedTestFile? TryParse(string reply, out string? problem)
    {
        var match = CodeBlock().Match(reply);
        if (!match.Success)
        {
            problem = "The reply has no ```csharp code block.";
            return null;
        }

        var source = match.Groups["code"].Value.Replace("\r\n", "\n", StringComparison.Ordinal).Trim() + "\n";
        var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        var testClass = root.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault();
        if (testClass is null)
        {
            problem = "The code block has no class.";
            return null;
        }

        var facts = testClass.Members
            .OfType<MethodDeclarationSyntax>()
            .Where(IsFact)
            .Select(m => m.Identifier.Text)
            .ToList();
        if (facts.Count == 0)
        {
            problem = "The test class has no [Fact] methods.";
            return null;
        }

        problem = null;
        return new GeneratedTestFile(source, facts);
    }

    /// <summary>The contents of the first C# code block of a reply, or null when there is none.</summary>
    public static string? ExtractCode(string reply) =>
        CodeBlock().Match(reply) is { Success: true } match
            ? match.Groups["code"].Value.Replace("\r\n", "\n", StringComparison.Ordinal).Trim() + "\n"
            : null;

    internal static bool IsFact(MethodDeclarationSyntax method) =>
        method.AttributeLists
            .SelectMany(list => list.Attributes)
            .Any(attribute => attribute.Name.ToString() is "Fact" or "FactAttribute" or "Xunit.Fact" or "Xunit.FactAttribute");

    [GeneratedRegex(@"```(?:csharp|cs|c#)[^\S\n]*\n(?<code>.*?)```", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CodeBlock();
}
