using System.Xml.Linq;

namespace Amber.Verification;

public enum TestOutcome
{
    Passed,
    Failed,
    Skipped,
    NotRun,
}

/// <param name="ClassName">Fully qualified test class, for example <c>LegacyPayroll.Calculos.Tests.CalculadoraInssTests</c>.</param>
/// <param name="Method">The test method name.</param>
/// <param name="FailureMessage">The assertion message on failure, which includes the <c>Expected</c> and <c>Actual</c> values.</param>
public sealed record TestResult(string ClassName, string Method, TestOutcome Outcome, string? FailureMessage);

/// <summary>Reads the xUnit.net v2+ XML results file (<c>-result-xml</c>).</summary>
internal static class TestResultsReader
{
    public static IReadOnlyList<TestResult> Parse(string xml)
    {
        var document = XDocument.Parse(xml);
        return document.Descendants("test")
            .Select(test => new TestResult(
                (string?)test.Attribute("type") ?? string.Empty,
                (string?)test.Attribute("method") ?? string.Empty,
                ParseOutcome((string?)test.Attribute("result")),
                test.Element("failure")?.Element("message")?.Value.Replace("\r\n", "\n", StringComparison.Ordinal)))
            .ToList();
    }

    private static TestOutcome ParseOutcome(string? result) => result switch
    {
        "Pass" => TestOutcome.Passed,
        "Fail" => TestOutcome.Failed,
        "Skip" => TestOutcome.Skipped,
        _ => TestOutcome.NotRun,
    };
}
