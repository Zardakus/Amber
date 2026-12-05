using System.Globalization;

namespace Amber.Verification.Tests;

public class TestCulturesTests
{
    [Theory]
    [InlineData("pt-BR", "invariant")]
    [InlineData("de-DE", "invariant")]
    [InlineData("en-US", "pt-BR")]
    [InlineData("", "pt-BR")]
    public void Alternative_FormatsNumbersDifferently(string primary, string expected)
    {
        var alternative = TestCultures.AlternativeTo(CultureInfo.GetCultureInfo(primary));

        Assert.Equal(expected, TestCultures.Describe(alternative));
        Assert.NotEqual(CultureInfo.GetCultureInfo(primary).NumberFormat.NumberDecimalSeparator, alternative.NumberFormat.NumberDecimalSeparator);
    }

    [Fact]
    public void FailingLine_ReadsUnixPathsToo()
    {
        var result = new TestResult("A", "M", TestOutcome.Failed, "x", "   at App.Tests.SutTests_Batch01.M() in /tmp/amber/x/Tests/Batch01.cs:line 9");

        Assert.Equal(9, result.FailingLine("Batch01.cs"));
    }

    [Fact]
    public void FailingLine_ComesFromTheTestFilesStackFrame()
    {
        var result = new TestResult("A", "M", TestOutcome.Failed, "x", """
               at Xunit.Assert.Equal(...) in /_/src/Assert.cs:line 99
               at App.Tests.SutTests_Batch01.M() in C:\tmp\amber\x\Tests\Batch01.cs:line 17
            """);

        Assert.Equal(17, result.FailingLine("Batch01.cs"));
        Assert.Null(result.FailingLine("Batch02.cs"));
    }
}
