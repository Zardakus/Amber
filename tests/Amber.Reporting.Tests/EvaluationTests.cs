using System.Text.Json;
using Amber.Analysis;
using Amber.Core;
using Amber.Generation;
using Amber.Verification.Coverage;
using Amber.Verification.Mutation;

namespace Amber.Reporting.Tests;

public class EvaluationTests
{
    private static readonly DateTimeOffset s_at = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Rows_AddUpIntoTheTotal()
    {
        var evaluation = Evaluate();

        var inss = evaluation.Classes[0];
        Assert.Equal((10, 8, 1, 1), (inss.Generated, inss.Delivered, inss.Trivial, inss.Quarantined));
        Assert.Equal(0.8889, inss.Convergence); // 8 of the 9 that assert something

        var total = evaluation.Total;
        Assert.Equal((4, 3), (total.Methods, total.Testable));
        Assert.Equal((14, 12), (total.Generated, total.Delivered));
        Assert.Equal(new Ratio(30, 40), total.Lines);
        Assert.Equal(new MutationTotals(9, 12), total.Mutation);
        Assert.Equal(0.75, total.Mutation!.Rate);
        Assert.Equal(3000, total.TotalTokens);
        Assert.Equal("1 class(es) failed", total.Problem);
    }

    [Fact]
    public void Markdown_IsTheReadmeTable()
    {
        var markdown = EvaluationMarkdownWriter.Write(Evaluate());

        Assert.Contains("Run on 2026-12-05 with `gemini` / `gemini-4-hydrogen` (replay model replies), 3 classes.", markdown, StringComparison.Ordinal);
        Assert.Equal("| `CalculadoraInss` | 2/2 | 10 | 8 | 88.9% | 2 | 1 | 75% | 50% | 75% | 1,500 | 1m 05s |", Row(markdown, "CalculadoraInss"));
        Assert.Equal("| `ControlePonto` | 1/2 | 4 | 4 | 100% | 2 | 1 | n/a | n/a | n/a | 1,500 | 20s |", Row(markdown, "ControlePonto"));
        Assert.Contains("| **Total** | 3/4 | 14 | 12 |", markdown, StringComparison.Ordinal);
        Assert.Contains("Not delivered: 1 trivial, 1 quarantined, 0 did not converge.", markdown, StringComparison.Ordinal);
        Assert.Contains("- `Broken`: GEMINI_API_KEY is not set.", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Json_HasTheRowsAndTheTotal()
    {
        using var json = JsonDocument.Parse(JsonReportWriter.Write(Evaluate()));
        var root = json.RootElement;

        Assert.Equal(EvaluationReport.CurrentSchemaVersion, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(3, root.GetProperty("classes").GetArrayLength());
        Assert.Equal(0.75, root.GetProperty("total").GetProperty("mutation").GetProperty("rate").GetDouble());
    }

    private static string Row(string markdown, string name) =>
        markdown.Split('\n').Single(l => l.StartsWith($"| `{name}`", StringComparison.Ordinal));

    private static EvaluationReport Evaluate()
    {
        var inss = Report(
            "LegacyPayroll.Calculos.CalculadoraInss", generated: 10, delivered: 8,
            [new RejectedTest("Trivial", "trivial", RejectionKind.Trivial)],
            [new RejectedTest("Hash", "non-deterministic", RejectionKind.Quarantined)],
            new ClassCoverage(30, 40, 2, 4, []),
            new MutationScore(9, 0, 3, 0, 1, []));
        var ponto = Report("LegacyPayroll.Ponto.ControlePonto", generated: 4, delivered: 4, [], [], null, null);
        return EvaluationReport.From(
            [
                new EvaluationRun(inss.ClassName, inss, TimeSpan.FromSeconds(65)),
                new EvaluationRun(ponto.ClassName, ponto, TimeSpan.FromSeconds(20)),
                new EvaluationRun("LegacyPayroll.Broken", null, TimeSpan.FromSeconds(1), "GEMINI_API_KEY is not set."),
            ],
            "gemini", "gemini-4-hydrogen", "replay", s_at);
    }

    private static RunReport Report(
        string className, int generated, int delivered, IReadOnlyList<RejectedTest> rejected, IReadOnlyList<RejectedTest> quarantined,
        ClassCoverage? coverage, MutationScore? mutation)
    {
        var analysis = new ClassAnalysis(
            "/src/App.csproj", "net10.0", className, IsStaticClass: false, ConstructorDependencies: [], ConstructionFindings: [],
            Methods:
            [
                new MethodAnalysis("A", "public int A()", false, MethodCategory.Testable, []),
                new MethodAnalysis("B", "public int B()", false, className.EndsWith("Ponto", StringComparison.Ordinal) ? MethodCategory.NotTestable : MethodCategory.Testable, []),
            ],
            Context: null);
        var batch = new BatchOutcome(
            1, ["A", "B"], generated, delivered, [], FixRounds: 1, FixedWithoutLlm: 2, FixedByLlm: 1, GuardRejections: 0,
            rejected, quarantined, null, InputTokens: 1000, OutputTokens: 500);
        var result = new GenerateResult(analysis, [batch], "/out/X.cs", delivered, null, null, false, coverage, null, mutation, null);
        return RunReport.From(new GenerateRequest("/src/App.csproj", className, "/out", new LlmSettings(), Mutation: mutation is not null), result, s_at);
    }
}
