using System.Globalization;
using System.Text.RegularExpressions;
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
/// <param name="StackTrace">The failure's stack trace, which points to the failing line of the test file.</param>
public sealed partial record TestResult(string ClassName, string Method, TestOutcome Outcome, string? FailureMessage, string? StackTrace = null)
{
    /// <summary>The 1-based line of the test file (by file name) where the failure was raised, if the stack trace shows it.</summary>
    public int? FailingLine(string testFileName)
    {
        if (StackTrace is null)
        {
            return null;
        }

        foreach (Match match in StackLine().Matches(StackTrace))
        {
            // Split on both separators: Path.GetFileName only knows the current OS's.
            var fileName = match.Groups["file"].Value.Split('/', '\\')[^1];
            if (string.Equals(fileName, testFileName, StringComparison.OrdinalIgnoreCase))
            {
                return int.Parse(match.Groups["line"].Value, CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    [GeneratedRegex(@" in (?<file>.+?):line (?<line>\d+)")]
    private static partial Regex StackLine();
}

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
                Normalize(test.Element("failure")?.Element("message")?.Value),
                Normalize(test.Element("failure")?.Element("stack-trace")?.Value)))
            .ToList();
    }

    private static string? Normalize(string? text) => text?.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static TestOutcome ParseOutcome(string? result) => result switch
    {
        "Pass" => TestOutcome.Passed,
        "Fail" => TestOutcome.Failed,
        "Skip" => TestOutcome.Skipped,
        _ => TestOutcome.NotRun,
    };
}
