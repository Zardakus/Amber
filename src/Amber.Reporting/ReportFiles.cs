namespace Amber.Reporting;

/// <summary>Writes both reports next to the test file: <c>&lt;Class&gt;Tests.report.md</c> and <c>.report.json</c>.</summary>
public static class ReportFiles
{
    public static async Task<(string Markdown, string Json)> WriteAsync(RunReport report, string outputDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputDirectory);
        var simpleName = report.ClassName[(report.ClassName.LastIndexOf('.') + 1)..];
        var stem = Path.Combine(outputDirectory, $"{simpleName}Tests.report");

        var markdown = stem + ".md";
        var json = stem + ".json";
        await File.WriteAllTextAsync(markdown, MarkdownReportWriter.Write(report), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(json, JsonReportWriter.Write(report), cancellationToken).ConfigureAwait(false);
        return (markdown, json);
    }
}
