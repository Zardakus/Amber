using Amber.Verification.Fixing;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Verification.Tests.Fixing;

public class ArrangeActGuardTests
{
    private const string Original = """
        [Fact]
        public void Total_Thousand_ReturnsValue()
        {
            // Arrange
            var calculator = new Calculator();

            // Act
            var result = calculator.Total(1000m);

            // Assert
            Assert.Equal(80m, result);
        }
        """;

    [Fact]
    public void ChangingOnlyTheAssert_IsAccepted()
    {
        Assert.True(Check(Original.Replace("Assert.Equal(80m, result);", "Assert.Equal(75.00m, result);\n    Assert.True(result > 0);", StringComparison.Ordinal)).Accepted);
    }

    [Fact]
    public void FormattingAndCommentChanges_AreAccepted()
    {
        var reformatted = Original
            .Replace("var calculator = new Calculator();", "var calculator   =   new Calculator(); // the subject", StringComparison.Ordinal)
            .Replace("Assert.Equal(80m, result);", "Assert.Equal(75m, result);", StringComparison.Ordinal);

        Assert.True(Check(reformatted).Accepted);
    }

    [Theory]
    [InlineData("var calculator = new Calculator();", "var calculator = new Calculator(rate: 2);", "Arrange")]
    [InlineData("calculator.Total(1000m)", "calculator.Total(900m)", "Act")]
    [InlineData("// Act", "// Do it", "markers")]
    [InlineData("Total_Thousand_ReturnsValue", "Total_Renamed", "renamed")]
    public void ChangingWhatTheTestExercises_IsRejected(string from, string to, string expectedReason)
    {
        var verdict = Check(Original.Replace(from, to, StringComparison.Ordinal));

        Assert.False(verdict.Accepted);
        Assert.Contains(expectedReason, verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ChangingAStringLiteralsSpacing_IsRejected()
    {
        var original = Original.Replace("calculator.Total(1000m)", "calculator.Parse(\"a b\")", StringComparison.Ordinal);
        var proposed = original.Replace("\"a b\"", "\"ab\"", StringComparison.Ordinal);

        Assert.False(ArrangeActGuard.Check(Parse(original), Parse(proposed)).Accepted);
    }

    [Fact]
    public void WrappingTheSameCallInRecordException_IsAccepted()
    {
        var proposed = Original
            .Replace("var result = calculator.Total(1000m);", "var exception = Record.Exception(() => calculator.Total(1000m));", StringComparison.Ordinal)
            .Replace("Assert.Equal(80m, result);", "Assert.IsType<ArgumentException>(exception);", StringComparison.Ordinal);

        Assert.True(Check(proposed).Accepted);
        Assert.True(ArrangeActGuard.Check(Parse(proposed), Parse(Original)).Accepted, "Unwrapping is accepted too.");
    }

    [Fact]
    public void WrappingADifferentCall_IsRejected()
    {
        var proposed = Original.Replace("var result = calculator.Total(1000m);", "var exception = Record.Exception(() => calculator.Total(0m));", StringComparison.Ordinal);

        Assert.False(Check(proposed).Accepted);
    }

    [Fact]
    public void OriginalWithoutMarkers_CannotBeChecked()
    {
        var unmarked = Original.Replace("// Act", string.Empty, StringComparison.Ordinal);

        var verdict = ArrangeActGuard.Check(Parse(unmarked), Parse(unmarked));

        Assert.False(verdict.Accepted);
        Assert.Contains("no // Act and // Assert markers", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Sections_SplitAtTheMarkers()
    {
        var sections = TestSections.Parse(Parse(Original));

        Assert.NotNull(sections);
        Assert.Equal((1, 1, 1), (sections.Arrange.Count, sections.Act.Count, sections.Assert.Count));
    }

    private static GuardVerdict Check(string proposed) => ArrangeActGuard.Check(Parse(Original), Parse(proposed));

    private static MethodDeclarationSyntax Parse(string method) =>
        (MethodDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(method)!;
}
