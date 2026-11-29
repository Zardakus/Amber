using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Verification.Fixing;

/// <param name="Source">The test file with the fix applied.</param>
/// <param name="Description">What changed, for the report: <c>expected 80m -> 75.00m</c>.</param>
public sealed record AssertionFix(string Source, string Description);

/// <summary>
/// Fixes a failing characterization test without the LLM when the failure is a scalar mismatch: the observed
/// value replaces the expected literal. Only the failing <c>Assert</c> call changes; Arrange and Act are untouched.
/// </summary>
public static class AssertionFixer
{
    /// <param name="testFileName">The file name in the sandbox, used to find the failing line in the stack trace.</param>
    /// <param name="culture">The culture the tests ran under: xUnit renders numbers with it.</param>
    public static AssertionFix? TryFix(string source, TestResult result, string testFileName, CultureInfo culture)
    {
        var failure = FailureMessage.Parse(result.FailureMessage);
        if (failure.Kind is not (FailureKind.EqualMismatch or FailureKind.BooleanMismatch or FailureKind.WrongExceptionType)
            || result.FailingLine(testFileName) is not { } line)
        {
            return null;
        }

        var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        var method = root.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == result.Method);
        var text = root.SyntaxTree.GetText();
        if (method is null || line < 1 || line > text.Lines.Count)
        {
            return null;
        }

        var lineSpan = text.Lines[line - 1].Span;
        var assertion = method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(i => i.Span.IntersectsWith(lineSpan) && AssertName(i) is not null);
        if (assertion is null)
        {
            return null;
        }

        return failure.Kind switch
        {
            FailureKind.EqualMismatch => FixEqual(root, assertion, failure, culture),
            FailureKind.BooleanMismatch => FixBoolean(root, assertion),
            FailureKind.WrongExceptionType => FixExceptionType(root, assertion, failure),
            _ => null,
        };
    }

    private static AssertionFix? FixEqual(CompilationUnitSyntax root, InvocationExpressionSyntax assertion, FailureMessage failure, CultureInfo culture)
    {
        if (AssertName(assertion) != "Equal" || assertion.ArgumentList.Arguments.Count < 2 || failure.Actual is null)
        {
            return null;
        }

        var expected = assertion.ArgumentList.Arguments[0].Expression;
        if (Literal.Render(expected, failure.Actual, culture) is not { } replacement)
        {
            return null;
        }

        var fixedRoot = root.ReplaceNode(expected, SyntaxFactory.ParseExpression(replacement).WithTriviaFrom(expected));
        return new AssertionFix(fixedRoot.ToFullString(), $"expected {expected} -> {replacement}");
    }

    /// <summary><c>Assert.True(x)</c> that failed becomes <c>Assert.False(x)</c>, and the other way around.</summary>
    private static AssertionFix? FixBoolean(CompilationUnitSyntax root, InvocationExpressionSyntax assertion)
    {
        if (assertion.Expression is not MemberAccessExpressionSyntax { Name: IdentifierNameSyntax name } access
            || name.Identifier.Text is not ("True" or "False"))
        {
            return null;
        }

        var flipped = name.Identifier.Text == "True" ? "False" : "True";
        var fixedRoot = root.ReplaceNode(access, access.WithName(SyntaxFactory.IdentifierName(flipped).WithTriviaFrom(name)));
        return new AssertionFix(fixedRoot.ToFullString(), $"Assert.{name.Identifier.Text} -> Assert.{flipped}");
    }

    /// <summary><c>Assert.IsType&lt;ArgumentException&gt;</c> that saw an <c>ArgumentNullException</c> expects that type instead.</summary>
    private static AssertionFix? FixExceptionType(CompilationUnitSyntax root, InvocationExpressionSyntax assertion, FailureMessage failure)
    {
        if (assertion.Expression is not MemberAccessExpressionSyntax { Name: GenericNameSyntax { TypeArgumentList.Arguments.Count: 1 } generic }
            || failure.Actual is not { } actual
            || !actual.StartsWith("typeof(", StringComparison.Ordinal) || !actual.EndsWith(')'))
        {
            return null;
        }

        var typeName = actual["typeof(".Length..^1];
        var oldType = generic.TypeArgumentList.Arguments[0];
        var fixedRoot = root.ReplaceNode(oldType, SyntaxFactory.ParseTypeName(typeName).WithTriviaFrom(oldType));
        return new AssertionFix(fixedRoot.ToFullString(), $"exception type {oldType} -> {typeName}");
    }

    /// <summary>The method name of an <c>Assert.X(...)</c> call, or null for any other invocation.</summary>
    internal static string? AssertName(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "Assert" } } access
            ? access.Name.Identifier.Text
            : null;

    /// <summary>Turns an xUnit-rendered value into a C# literal of the same kind as the literal it replaces.</summary>
    internal static class Literal
    {
        public static string? Render(ExpressionSyntax expected, string actual, CultureInfo culture)
        {
            if (actual.Contains("···", StringComparison.Ordinal))
            {
                return null; // xUnit truncated the value: we don't know it in full
            }

            var negated = expected is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression, Operand: LiteralExpressionSyntax };
            var literal = expected as LiteralExpressionSyntax ?? (expected as PrefixUnaryExpressionSyntax)?.Operand as LiteralExpressionSyntax;
            if (literal is null || (expected is PrefixUnaryExpressionSyntax && !negated))
            {
                return null; // not a literal: the LLM has to decide
            }

            return literal.Kind() switch
            {
                SyntaxKind.StringLiteralExpression or SyntaxKind.NullLiteralExpression => RenderString(actual),
                SyntaxKind.CharacterLiteralExpression => RenderChar(actual),
                SyntaxKind.TrueLiteralExpression or SyntaxKind.FalseLiteralExpression => actual switch
                {
                    "True" => "true",
                    "False" => "false",
                    _ => null,
                },
                SyntaxKind.NumericLiteralExpression => RenderNumber(literal.Token, actual, culture),
                _ => null,
            };
        }

        /// <summary>
        /// xUnit renders a string in quotes, escaping backslashes and control characters (<c>\\</c>, <c>\n</c>) but not
        /// inner quotes, and the message escapes that once more: <c>a"b\c</c> arrives as <c>\"a\"b\\\\c\"</c>.
        /// Undo the outer escaping, then escape the inner quotes to get a valid C# literal.
        /// </summary>
        private static string? RenderString(string actual)
        {
            if (actual == "null")
            {
                return "null";
            }

            var rendered = UnescapeOnce(actual);
            if (rendered.Length < 2 || rendered[0] != '"' || rendered[^1] != '"')
            {
                return null;
            }

            var inner = rendered[1..^1];
            var literal = new StringBuilder("\"");
            for (var i = 0; i < inner.Length; i++)
            {
                if (inner[i] == '\\' && i + 1 < inner.Length)
                {
                    literal.Append(inner, i, 2); // an escape sequence xUnit already wrote in C# form
                    i++;
                }
                else
                {
                    literal.Append(inner[i] == '"' ? "\\\"" : inner[i].ToString());
                }
            }

            var text = literal.Append('"').ToString();
            return IsLiteral(text, SyntaxKind.StringLiteralExpression) ? text : null;
        }

        private static string? RenderChar(string actual)
        {
            if (IsLiteral(actual, SyntaxKind.CharacterLiteralExpression))
            {
                return actual;
            }

            var unescaped = UnescapeOnce(actual);
            return IsLiteral(unescaped, SyntaxKind.CharacterLiteralExpression) ? unescaped : null;
        }

        private static string? RenderNumber(SyntaxToken original, string actual, CultureInfo culture)
        {
            var styles = NumberStyles.Float | NumberStyles.AllowThousands;
            var suffix = new string(original.Text.Reverse().TakeWhile(char.IsLetter).Reverse().ToArray());
            switch (original.Value)
            {
                case decimal when decimal.TryParse(actual, styles, culture, out var value):
                    return value.ToString(CultureInfo.InvariantCulture) + "m";
                case double when double.TryParse(actual, styles, culture, out var value) && double.IsFinite(value):
                    var text = value.ToString("R", CultureInfo.InvariantCulture);
                    return text.Contains('.', StringComparison.Ordinal) || text.Contains('E', StringComparison.Ordinal) ? text : text + ".0";
                case float when float.TryParse(actual, styles, culture, out var value) && float.IsFinite(value):
                    return value.ToString("R", CultureInfo.InvariantCulture) + "f";
                case int when int.TryParse(actual, NumberStyles.Integer, culture, out var value):
                    return value.ToString(CultureInfo.InvariantCulture);
                case long when long.TryParse(actual, NumberStyles.Integer, culture, out var value):
                    return value.ToString(CultureInfo.InvariantCulture) + suffix;
                case uint when uint.TryParse(actual, NumberStyles.Integer, culture, out var value):
                    return value.ToString(CultureInfo.InvariantCulture) + suffix;
                case ulong when ulong.TryParse(actual, NumberStyles.Integer, culture, out var value):
                    return value.ToString(CultureInfo.InvariantCulture) + suffix;
                default:
                    return null;
            }
        }

        private static string UnescapeOnce(string text)
        {
            var builder = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] is '\\' or '"' or '\'')
                {
                    builder.Append(text[i + 1]);
                    i++;
                }
                else
                {
                    builder.Append(text[i]);
                }
            }

            return builder.ToString();
        }

        private static bool IsLiteral(string text, SyntaxKind kind)
        {
            var expression = SyntaxFactory.ParseExpression(text);
            return expression.IsKind(kind) && !expression.ContainsDiagnostics && expression.FullSpan.Length == text.Length;
        }
    }
}
