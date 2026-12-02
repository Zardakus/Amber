using Amber.Verification.Fixing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Verification.Quality;

/// <summary>Why a test asserts nothing worth keeping. Checked in this order; the first match wins.</summary>
public enum TrivialityRule
{
    /// <summary>No <c>// Act</c> and <c>// Assert</c> markers: the sections (and the guard) can't be checked.</summary>
    NoSections,

    /// <summary>The Assert section has no assertion at all.</summary>
    NoAssertion,

    /// <summary>Every assertion is constant: <c>Assert.True(true)</c>, <c>Assert.Equal(1, 1)</c>, <c>Assert.Equal(x, x)</c>.</summary>
    ConstantAssertion,

    /// <summary>
    /// Only <c>NotNull</c>/<c>Null</c>/<c>IsType</c>-style checks on a returned value; for a captured exception,
    /// only <c>NotNull</c>/<c>Null</c> (which says it threw something, not what).
    /// </summary>
    TypeOrNullOnly,

    /// <summary>No assertion reads what the Act produced (or, for a void call, anything the Arrange set up).</summary>
    IndependentOfAct,

    /// <summary>Same Arrange and Act as an earlier test.</summary>
    Duplicate,
}

public sealed record TrivialTest(string Name, TrivialityRule Rule, string Reason);

/// <summary>
/// Rejects generated tests that would pass without characterizing anything. Purely syntactic, so it is cheap
/// enough to run on every reply and again after the fix loop. Each rule is small and tested on its own.
/// </summary>
public static class TrivialityGate
{
    private static readonly HashSet<string> s_typeOrNullChecks = new(StringComparer.Ordinal)
    {
        "NotNull", "Null", "IsType", "IsNotType", "IsAssignableFrom", "IsNotAssignableFrom",
    };

    private static readonly HashSet<string> s_identityChecks = new(StringComparer.Ordinal)
    {
        "Equal", "NotEqual", "Same", "NotSame", "Equivalent", "StrictEqual", "NotStrictEqual",
    };

    private static readonly HashSet<string> s_receivedCalls = new(StringComparer.Ordinal)
    {
        "Received", "DidNotReceive", "ReceivedWithAnyArgs", "DidNotReceiveWithAnyArgs",
    };

    /// <summary>The trivial tests of a file, in source order. Duplicates are judged against earlier tests.</summary>
    public static IReadOnlyList<TrivialTest> Find(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var trivial = new List<TrivialTest>();
        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(IsFact))
        {
            if (Check(method, seen) is { } found)
            {
                trivial.Add(found);
            }
        }

        return trivial;
    }

    private static TrivialTest? Check(MethodDeclarationSyntax method, Dictionary<string, string> seen)
    {
        var name = method.Identifier.Text;
        if (TestSections.Parse(method) is not { } sections)
        {
            return new TrivialTest(name, TrivialityRule.NoSections, "no // Act and // Assert markers");
        }

        var assertions = sections.Assert.SelectMany(s => s.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()).Where(IsAssertion).ToList();
        if (assertions.Count == 0)
        {
            return new TrivialTest(name, TrivialityRule.NoAssertion, "the Assert section has no assertion");
        }

        if (assertions.All(IsConstant))
        {
            return new TrivialTest(name, TrivialityRule.ConstantAssertion, "every assertion is constant: " + assertions[0].WithoutTrivia());
        }

        var capturesException = sections.Act.Any(s => s.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(IsRecordException));
        if (OnlyTypeOrNull(assertions, capturesException))
        {
            return new TrivialTest(
                name,
                TrivialityRule.TypeOrNullOnly,
                capturesException
                    ? "only checks whether an exception was thrown, not its type"
                    : "only checks that the result is (not) null or of a type, not its value");
        }

        var actVariables = DeclaredLocals(sections.Act);
        var watched = actVariables.Count > 0 ? actVariables : DeclaredLocals(sections.Arrange);
        if (!assertions.Any(a => References(a, watched)))
        {
            return new TrivialTest(
                name,
                TrivialityRule.IndependentOfAct,
                actVariables.Count > 0
                    ? $"no assertion reads {string.Join(" or ", actVariables.Order(StringComparer.Ordinal).Select(v => $"'{v}'"))}"
                    : "no assertion reads anything the test set up");
        }

        var key = Tokens(sections.Arrange.Concat(sections.Act));
        if (seen.TryGetValue(key, out var original))
        {
            return new TrivialTest(name, TrivialityRule.Duplicate, $"same Arrange and Act as {original}");
        }

        seen[key] = name;
        return null;
    }

    /// <summary><c>Assert.X(...)</c>, or an NSubstitute check such as <c>repo.Received(1).Save(x)</c>.</summary>
    private static bool IsAssertion(InvocationExpressionSyntax invocation) =>
        AssertionFixer.AssertName(invocation) is not null
        || invocation.Expression is MemberAccessExpressionSyntax
        {
            Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: var call } },
        } && s_receivedCalls.Contains(call);

    private static bool IsConstant(InvocationExpressionSyntax assertion)
    {
        if (AssertionFixer.AssertName(assertion) is not { } name)
        {
            return false; // NSubstitute checks always read a substitute
        }

        var arguments = assertion.ArgumentList.Arguments;
        if (!arguments.Any(a => a.Expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any()))
        {
            return true; // only literals: Assert.True(true), Assert.Equal(1, 1)
        }

        return s_identityChecks.Contains(name)
            && arguments.Count >= 2
            && Tokens([arguments[0].Expression]) == Tokens([arguments[1].Expression]);
    }

    private static bool OnlyTypeOrNull(IReadOnlyList<InvocationExpressionSyntax> assertions, bool capturesException)
    {
        var names = assertions.Select(AssertionFixer.AssertName).ToList();
        if (names.Any(n => n is null))
        {
            return false; // an NSubstitute check says something real
        }

        return capturesException
            ? names.All(n => n is "NotNull" or "Null")
            : names.All(n => s_typeOrNullChecks.Contains(n!));
    }

    private static bool IsRecordException(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax
        {
            Expression: IdentifierNameSyntax { Identifier.Text: "Record" },
            Name.Identifier.Text: "Exception" or "ExceptionAsync",
        };

    private static HashSet<string> DeclaredLocals(IEnumerable<StatementSyntax> statements) =>
        statements
            .SelectMany(s => s.DescendantNodesAndSelf().OfType<VariableDeclaratorSyntax>())
            .Select(v => v.Identifier.Text)
            .ToHashSet(StringComparer.Ordinal);

    private static bool References(SyntaxNode node, IReadOnlySet<string> names) =>
        node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(i => names.Contains(i.Identifier.Text));

    private static string Tokens(IEnumerable<SyntaxNode> nodes) =>
        string.Join('\u0001', nodes.SelectMany(n => n.DescendantTokens()).Select(t => t.Text));

    private static bool IsFact(MethodDeclarationSyntax method) =>
        method.AttributeLists.SelectMany(l => l.Attributes)
            .Any(a => a.Name.ToString() is "Fact" or "FactAttribute" or "Xunit.Fact" or "Xunit.FactAttribute");
}
