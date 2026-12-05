using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Verification.Fixing;

/// <summary>A test method's body split at its <c>// Arrange</c>, <c>// Act</c> and <c>// Assert</c> comments.</summary>
public sealed record TestSections(
    IReadOnlyList<StatementSyntax> Arrange,
    IReadOnlyList<StatementSyntax> Act,
    IReadOnlyList<StatementSyntax> Assert)
{
    /// <summary>Splits a method; null when it has no block body or no <c>// Act</c> and <c>// Assert</c> markers.</summary>
    public static TestSections? Parse(MethodDeclarationSyntax method)
    {
        if (method.Body is not { } body)
        {
            return null;
        }

        var arrange = new List<StatementSyntax>();
        var act = new List<StatementSyntax>();
        var assert = new List<StatementSyntax>();
        var current = arrange;
        bool sawAct = false, sawAssert = false;

        foreach (var statement in body.Statements)
        {
            switch (Marker(statement))
            {
                case "act":
                    current = act;
                    sawAct = true;
                    break;
                case "assert":
                    current = assert;
                    sawAssert = true;
                    break;
                case "arrange":
                    current = arrange;
                    break;
            }

            current.Add(statement);
        }

        return sawAct && sawAssert ? new TestSections(arrange, act, assert) : null;
    }

    /// <summary>The last section marker in a statement's leading comments: <c>// Act</c> -> <c>act</c>.</summary>
    private static string? Marker(StatementSyntax statement)
    {
        string? marker = null;
        foreach (var trivia in statement.GetLeadingTrivia().Where(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia)))
        {
            var text = trivia.ToString().TrimStart('/').Trim().TrimEnd(':').ToLowerInvariant();
            marker = text switch
            {
                "arrange" => "arrange",
                "act" => "act",
                "assert" => "assert",
                _ => marker,
            };
        }

        return marker;
    }
}

public sealed record GuardVerdict(bool Accepted, string? Reason)
{
    public static readonly GuardVerdict Ok = new(true, null);

    public static GuardVerdict Reject(string reason) => new(false, reason);
}

/// <summary>
/// Checks an LLM's fix of a failing characterization test: the Arrange and Act sections must be syntactically
/// identical to the original, so the test still exercises the same inputs, and only the expectations change.
/// The one allowed change to the Act is wrapping the same call in <c>Record.Exception(() => ...)</c> when it
/// throws (or unwrapping it when it doesn't), because then "it throws" (or "it returns") is the observed behavior.
/// </summary>
public static class ArrangeActGuard
{
    public static GuardVerdict Check(MethodDeclarationSyntax original, MethodDeclarationSyntax proposed)
    {
        if (original.Identifier.Text != proposed.Identifier.Text)
        {
            return GuardVerdict.Reject("the fix renamed the test");
        }

        if (TestSections.Parse(original) is not { } before)
        {
            return GuardVerdict.Reject("the original test has no // Act and // Assert markers, so a fix can't be checked");
        }

        if (TestSections.Parse(proposed) is not { } after)
        {
            return GuardVerdict.Reject("the fix removed the // Act or // Assert markers");
        }

        if (!SameStatements(before.Arrange, after.Arrange))
        {
            return GuardVerdict.Reject("the fix changed the Arrange section");
        }

        if (!SameStatements(before.Act, after.Act)
            && !IsWrappedInRecordException(before.Act, after.Act)
            && !IsWrappedInRecordException(after.Act, before.Act))
        {
            return GuardVerdict.Reject("the fix changed the Act section");
        }

        return after.Assert.Count == 0 ? GuardVerdict.Reject("the fix left the Assert section empty") : GuardVerdict.Ok;
    }

    private static bool SameStatements(IReadOnlyList<StatementSyntax> a, IReadOnlyList<StatementSyntax> b) =>
        a.Count == b.Count && a.Zip(b).All(pair => Normalize(pair.First) == Normalize(pair.Second));

    /// <summary><c>var result = sut.M(x);</c> (or <c>sut.M(x);</c>) became <c>var exception = Record.Exception(() => sut.M(x));</c>.</summary>
    private static bool IsWrappedInRecordException(IReadOnlyList<StatementSyntax> before, IReadOnlyList<StatementSyntax> after)
    {
        if (before.Count != 1 || after.Count != 1 || CalledExpression(before[0]) is not { } call)
        {
            return false;
        }

        return CalledExpression(after[0]) is InvocationExpressionSyntax
        {
            Expression: MemberAccessExpressionSyntax
            {
                Expression: IdentifierNameSyntax { Identifier.Text: "Record" },
                Name.Identifier.Text: "Exception" or "ExceptionAsync",
            },
            ArgumentList.Arguments: [{ Expression: LambdaExpressionSyntax { ExpressionBody: { } body } }],
        }
        && Normalize(body) == Normalize(call);
    }

    /// <summary>The expression an Act statement evaluates: the initializer of <c>var x = ...;</c> or the expression of <c>...;</c>.</summary>
    private static ExpressionSyntax? CalledExpression(StatementSyntax statement) => statement switch
    {
        LocalDeclarationStatementSyntax { Declaration.Variables: [{ Initializer.Value: var value }] } => value,
        ExpressionStatementSyntax { Expression: var expression } => expression,
        _ => null,
    };

    /// <summary>The node's tokens without comments or formatting, so only real changes count (string contents included).</summary>
    private static string Normalize(SyntaxNode node) =>
        string.Join('\u0001', node.DescendantTokens().Select(token => token.Text));
}
