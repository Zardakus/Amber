using System.Globalization;
using Amber.Verification.Fixing;

namespace Amber.Verification.Tests.Fixing;

public class AssertionFixerTests
{
    private static readonly CultureInfo s_ptBr = CultureInfo.GetCultureInfo("pt-BR");

    [Theory]
    [InlineData("80m", "75,00", "75.00m")]
    [InlineData("1m", "1234,5", "1234.5m")]
    [InlineData("5m", "-5", "-5m")]
    [InlineData("-5m", "5", "5m")]
    [InlineData("30", "24", "24")]
    [InlineData("1L", "9000000000", "9000000000L")]
    [InlineData("0.3", "0,30000000000000004", "0.30000000000000004")]
    [InlineData("2.0", "3", "3.0")]
    [InlineData("true", "False", "false")]
    [InlineData("'a'", "'b'", "'b'")]
    [InlineData("\"x\"", "null", "null")]
    [InlineData("\"12;Ana;1234.56\"", "\\\"12;Ana;1.234,56\\\"", "\"12;Ana;1.234,56\"")]
    [InlineData("\"x\"", "\\\"a\\\"b\\\\\\\\c\\\\nd\\\\té\\\"", "\"a\\\"b\\\\c\\nd\\té\"")]
    public void EqualMismatch_ReplacesTheExpectedLiteralWithTheObservedValue(string expected, string actual, string fixedLiteral)
    {
        var fix = Fix($"Assert.Equal({expected}, result);", $"Assert.Equal() Failure: Values differ\nExpected: x\nActual:   {actual}", s_ptBr);

        Assert.NotNull(fix);
        Assert.Contains($"Assert.Equal({fixedLiteral}, result);", fix.Source, StringComparison.Ordinal);
        Assert.Contains("var result = Sut.Compute(1000m);", fix.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void Numbers_AreReadInTheCultureTheTestsRanUnder()
    {
        var fix = Fix("Assert.Equal(80m, result);", "Assert.Equal() Failure: Values differ\nExpected: 80\nActual:   1234.5", CultureInfo.InvariantCulture);

        Assert.Contains("Assert.Equal(1234.5m, result);", fix?.Source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Assert.Equal(expected, result);", "Assert.Equal() Failure: Values differ\nExpected: 1\nActual:   2")]
    [InlineData("Assert.Equal(\"x\", result);", "Assert.Equal() Failure: Strings differ\nExpected: ···\\\"aaaY\\\"\nActual:   ···\\\"aaaZ\\\"")]
    [InlineData("Assert.Equal(1, result);", "Assert.Equal() Failure: Values differ\nExpected: 1\nActual:   [1, 2]")]
    [InlineData("Assert.Equal(1, result);", "System.FormatException : The input string 'x' was not in a correct format.")]
    [InlineData("Assert.Contains(1, result);", "Assert.Contains() Failure: Item not found in collection")]
    public void NotAScalarLiteralMismatch_IsLeftToTheLlm(string assertion, string message)
    {
        Assert.Null(Fix(assertion, message, s_ptBr));
    }

    [Fact]
    public void BooleanMismatch_FlipsTheAssertion()
    {
        var fix = Fix("Assert.True(result);", "Assert.True() Failure\nExpected: True\nActual:   False", s_ptBr);

        Assert.Contains("Assert.False(result);", fix?.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void WrongExceptionType_ExpectsTheTypeThatWasThrown()
    {
        var fix = Fix(
            "Assert.IsType<ArgumentException>(result);",
            "Assert.IsType() Failure: Value is not the exact type\nExpected: typeof(System.ArgumentException)\nActual:   typeof(System.ArgumentNullException)",
            s_ptBr);

        Assert.Contains("Assert.IsType<System.ArgumentNullException>(result);", fix?.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void FailureOutsideAnAssertCall_IsNotTouched()
    {
        // The stack trace points at the Act line.
        Assert.Null(Fix("Assert.Equal(1, result);", "Assert.Equal() Failure: Values differ\nExpected: 1\nActual:   2", s_ptBr, failingLine: 9));
    }

    /// <summary>A one-test file whose Assert is on line 12; the failure is reported there unless told otherwise.</summary>
    private static AssertionFix? Fix(string assertion, string message, CultureInfo culture, int failingLine = 12)
    {
        var source = $$"""
            using System;
            using Xunit;
            namespace App.Tests;
            public class SutTests_Batch01
            {
                [Fact]
                public void Compute_Thousand_ReturnsValue()
                {
                    // Act
                    var result = Sut.Compute(1000m);
                    // Assert
                    {{assertion}}
                }
            }
            """;
        var result = new TestResult(
            "App.Tests.SutTests_Batch01",
            "Compute_Thousand_ReturnsValue",
            TestOutcome.Failed,
            message,
            $"   at App.Tests.SutTests_Batch01.Compute_Thousand_ReturnsValue() in /tmp/amber/x/Tests/Batch01.cs:line {failingLine}");
        return AssertionFixer.TryFix(source, result, "Batch01.cs", culture);
    }
}
