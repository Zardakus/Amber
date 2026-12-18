using System.Text.Json;
using Amber.Analysis;
using Amber.Core;
using Amber.Generation;
using Amber.Verification.Coverage;
using Amber.Verification.Mutation;

namespace Amber.Reporting.Tests;

public class ReportTests
{
    private static readonly DateTimeOffset s_at = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Summary_AddsUpTheBatches()
    {
        var summary = RunReport.From(Request(), Result(), s_at).Summary;

        Assert.Equal((2, 1, 1), (summary.Methods, summary.Testable, summary.NotTestable));
        Assert.Equal((5, 2), (summary.Generated, summary.Delivered));
        Assert.Equal(1, summary.Rejected[RejectionKind.Trivial]);
        Assert.Equal(1, summary.Rejected[RejectionKind.DidNotConverge]);
        Assert.Equal(1, summary.Quarantined);
        Assert.Equal((2, 1, 1, 1), (summary.FixedWithoutLlm, summary.FixedByLlm, summary.LlmFixRounds, summary.GuardRejections));
        Assert.Equal(1500, summary.TotalTokens);
    }

    [Fact]
    public void Markdown_ShowsTheSummaryMethodsBatchesAndCoverage()
    {
        var markdown = MarkdownReportWriter.Write(RunReport.From(Request(), Result(), s_at));

        Assert.StartsWith("# Amber report: `App.Calc`", markdown, StringComparison.Ordinal);
        Assert.Contains("Generated 2026-12-01 12:00 UTC with `gemini` / `gemini-4-hydrogen`", markdown, StringComparison.Ordinal);
        Assert.Contains("Delivered: `CalcTests.cs`, 2 tests, all passing 3 times", markdown, StringComparison.Ordinal);
        Assert.Contains("| Tests | 5 generated, **2 delivered** |", markdown, StringComparison.Ordinal);
        Assert.Contains("| Rejected | 2 (1 trivial, 1 did not converge) |", markdown, StringComparison.Ordinal);
        Assert.Contains("| Coverage | lines 75% (3/4), branches 50% (1/2) |", markdown, StringComparison.Ordinal);
        Assert.Contains("clock: `DateTime.Now` at `Calc.cs:9` (via Today)", markdown, StringComparison.Ordinal);
        Assert.Contains("| `Total_Weird` | trivial | trivial (ConstantAssertion): every assertion is constant |", markdown, StringComparison.Ordinal);
        Assert.Contains("| `Code_Hash` | quarantined |", markdown, StringComparison.Ordinal);
        Assert.Contains("| `Total(System.Decimal)` | 75% (3/4) | 50% (1/2) |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Markdown_KeepsTableCellsIntact()
    {
        var result = Result() with
        {
            Batches = [Batch() with { Rejected = [new RejectedTest("T", "failed: a | b\nc", RejectionKind.DidNotConverge)] }],
        };

        var markdown = MarkdownReportWriter.Write(RunReport.From(Request(), result, s_at));

        Assert.Contains("| `T` | did not converge | failed: a \\| b c |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Markdown_ExplainsWhyNothingWasDelivered()
    {
        var result = Result() with { OutputFile = null, AcceptedTests = 0, Problem = "No generated test passed.", Coverage = null, CoverageProblem = "no tests were delivered" };

        var markdown = MarkdownReportWriter.Write(RunReport.From(Request(), result, s_at));

        Assert.Contains("**No test was delivered**: No generated test passed.", markdown, StringComparison.Ordinal);
        Assert.Contains("| Coverage | not available: no tests were delivered |", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Json_IsCamelCaseWithEnumsAsStrings()
    {
        var json = JsonReportWriter.Write(RunReport.From(Request(), Result(), s_at));
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(RunReport.CurrentSchemaVersion, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("App.Calc", root.GetProperty("className").GetString());
        Assert.Equal(1, root.GetProperty("summary").GetProperty("rejected").GetProperty("trivial").GetInt32());
        Assert.Equal("notTestable", root.GetProperty("methods")[1].GetProperty("category").GetString());
        Assert.Equal("trivial", root.GetProperty("batches")[0].GetProperty("rejected")[0].GetProperty("kind").GetString());
        Assert.Equal(0.75, root.GetProperty("coverage").GetProperty("lines").GetProperty("rate").GetDouble());
        Assert.DoesNotContain("\r", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Mutation_ListsTheChangesNoTestNoticed()
    {
        var mutation = new MutationScore(3, 0, 1, 0, 2, [new SurvivingMutant(24, "Equality mutation", "faltas <= 14", "faltas < 14", Covered: true)]);
        var report = RunReport.From(Request() with { Mutation = true }, Result() with { Mutation = mutation }, s_at);

        var markdown = MarkdownReportWriter.Write(report);
        using var json = JsonDocument.Parse(JsonReportWriter.Write(report));

        Assert.Contains("| Mutation score | 75% (3 of 4 mutants detected) |", markdown, StringComparison.Ordinal);
        Assert.Contains("| 24 | Equality mutation | `faltas <= 14` | `faltas < 14` | yes |", markdown, StringComparison.Ordinal);
        Assert.Equal(0.75, json.RootElement.GetProperty("mutation").GetProperty("score").GetDouble());
        Assert.True(json.RootElement.GetProperty("settings").GetProperty("mutation").GetBoolean());
    }

    [Fact]
    public void Mutation_IsLeftOut_WhenNotRequested()
    {
        var markdown = MarkdownReportWriter.Write(RunReport.From(Request(), Result(), s_at));

        Assert.DoesNotContain("Mutation", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Mutation_ExplainsWhyThereIsNoScore()
    {
        var report = RunReport.From(Request() with { Mutation = true }, Result() with { MutationProblem = "Stryker produced no report (exit code 1): boom" }, s_at);

        Assert.Contains("| Mutation score | not available: Stryker produced no report (exit code 1): boom |", MarkdownReportWriter.Write(report), StringComparison.Ordinal);
    }

    [Fact]
    public void VisualBasic_NamesTheLanguage_ListsWarnings_AndExplainsTheSkippedMutation()
    {
        var result = Result();
        var warning = new AnalysisWarning(
            "late-binding", "Late-bound call, the classification cannot see what it calls", "documento.Length", new SourceLocation("Cadastro/CadastroDependentes.vb", 56), []);
        var analysis = result.Analysis with
        {
            Methods =
            [
                new MethodAnalysis("TamanhoDoDocumento", "Public Function TamanhoDoDocumento(documento As Object) As Integer", false, MethodCategory.Testable, [])
                {
                    Warnings = [warning],
                },
            ],
            Language = "Visual Basic",
        };
        var report = RunReport.From(
            Request() with { Mutation = true },
            result with { Analysis = analysis, MutationProblem = MutationRunner.VisualBasicSkipped },
            s_at);

        var markdown = MarkdownReportWriter.Write(report);
        using var json = JsonDocument.Parse(JsonReportWriter.Write(report));

        Assert.Contains("target framework `net10.0`, Visual Basic code under test.", markdown, StringComparison.Ordinal);
        Assert.Contains("| Method | Testable | Why not | Warnings |", markdown, StringComparison.Ordinal);
        Assert.Contains(
            "| `Public Function TamanhoDoDocumento(documento As Object) As Integer` | yes |  | late-binding: `documento.Length` at `Cadastro/CadastroDependentes.vb:56` |",
            markdown,
            StringComparison.Ordinal);
        Assert.Contains("| Mutation score | not available: Stryker.NET mutates C# and F# only, so it was skipped for Visual Basic", markdown, StringComparison.Ordinal);

        Assert.Equal(2, json.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("Visual Basic", json.RootElement.GetProperty("language").GetString());
        var serialized = json.RootElement.GetProperty("methods")[0].GetProperty("warnings")[0];
        Assert.Equal("late-binding", serialized.GetProperty("kind").GetString());
        Assert.Equal("documento.Length", serialized.GetProperty("code").GetString());
        Assert.Equal(MutationRunner.VisualBasicSkipped, json.RootElement.GetProperty("mutationProblem").GetString());
    }

    [Fact]
    public void CSharp_NamesTheLanguage_AndHasNoWarningsColumnWithoutWarnings()
    {
        var report = RunReport.From(Request(), Result(), s_at);

        var markdown = MarkdownReportWriter.Write(report);
        using var json = JsonDocument.Parse(JsonReportWriter.Write(report));

        Assert.Contains("target framework `net10.0`, C# code under test.", markdown, StringComparison.Ordinal);
        Assert.Contains("| Method | Testable | Why not |\n|---|---|---|\n", markdown, StringComparison.Ordinal);
        Assert.Equal("C#", json.RootElement.GetProperty("language").GetString());
    }

    [Fact]
    public async Task Files_AreNamedAfterTheTestClass()
    {
        var directory = Path.Combine(Path.GetTempPath(), "amber-report-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var (markdown, json) = await ReportFiles.WriteAsync(RunReport.From(Request(), Result(), s_at), directory, TestContext.Current.CancellationToken);

            Assert.Equal("CalcTests.report.md", Path.GetFileName(markdown));
            Assert.Equal("CalcTests.report.json", Path.GetFileName(json));
            Assert.True(File.Exists(markdown) && File.Exists(json));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static GenerateRequest Request() => new("/src/App.csproj", "App.Calc", "/out", new LlmSettings());

    private static BatchOutcome Batch() => new(
        Number: 1,
        Methods: ["Total", "Code"],
        Generated: 5,
        Passed: 2,
        Delivered: ["Total_Thousand", "Total_Zero"],
        FixRounds: 1,
        FixedWithoutLlm: 2,
        FixedByLlm: 1,
        GuardRejections: 1,
        Rejected:
        [
            new RejectedTest("Total_Weird", "trivial (ConstantAssertion): every assertion is constant", RejectionKind.Trivial),
            new RejectedTest("Total_Cheat", "did not converge after 1 LLM fix rounds", RejectionKind.DidNotConverge),
        ],
        Quarantined: [new RejectedTest("Code_Hash", "non-deterministic: the observed value changed between runs", RejectionKind.Quarantined)],
        Problem: null,
        InputTokens: 1000,
        OutputTokens: 500);

    private static GenerateResult Result()
    {
        var analysis = new ClassAnalysis(
            "/src/App.csproj",
            "net10.0",
            "App.Calc",
            IsStaticClass: false,
            ConstructorDependencies: [],
            ConstructionFindings: [],
            Methods:
            [
                new MethodAnalysis("Total", "public decimal Total(decimal amount)", false, MethodCategory.Testable, []),
                new MethodAnalysis("Stamp", "public string Stamp()", false, MethodCategory.NotTestable,
                    [new DependencyFinding("clock", "Reads the system clock", "DateTime.Now", new SourceLocation("Calc.cs", 9), ["Today"])]),
            ],
            Context: null);

        var coverage = new ClassCoverage(3, 4, 1, 2, [new MethodCoverage("Total(System.Decimal)", 3, 4, 1, 2)]);
        return new GenerateResult(analysis, [Batch()], "/out/CalcTests.cs", 2, null, null, false, coverage, null);
    }
}
