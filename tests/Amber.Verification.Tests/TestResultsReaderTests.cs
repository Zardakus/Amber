namespace Amber.Verification.Tests;

public class TestResultsReaderTests
{
    [Fact]
    public void Parse_ReadsOutcomesAndFailureMessages()
    {
        const string xml = """
            <assemblies schema-version="3">
              <assembly name="Amber.Sandbox.dll" total="3" passed="1" failed="1" skipped="1">
                <collection name="c" total="3">
                  <test name="App.Tests.CalcTests.Add" type="App.Tests.CalcTests" method="Add" result="Pass" />
                  <test name="App.Tests.CalcTests.Sub" type="App.Tests.CalcTests" method="Sub" result="Fail">
                    <failure exception-type="Xunit.Sdk.EqualException"><message>Assert.Equal() Failure: Values differ
            Expected: 100
            Actual:   120</message><stack-trace>at ...</stack-trace></failure>
                  </test>
                  <test name="App.Tests.CalcTests.Mul" type="App.Tests.CalcTests" method="Mul" result="Skip" />
                </collection>
              </assembly>
            </assemblies>
            """;

        var results = TestResultsReader.Parse(xml);

        Assert.Equal(
            [TestOutcome.Passed, TestOutcome.Failed, TestOutcome.Skipped],
            results.Select(r => r.Outcome));
        Assert.All(results, r => Assert.Equal("App.Tests.CalcTests", r.ClassName));
        Assert.Contains("Actual:   120", results[1].FailureMessage, StringComparison.Ordinal);
        Assert.Null(results[0].FailureMessage);
    }
}
