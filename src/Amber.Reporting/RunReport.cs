using Amber.Analysis;
using Amber.Core;

namespace Amber.Reporting;

/// <summary>
/// Everything a run produced, in the shape of the JSON report. The Markdown report is rendered from the same model,
/// so the two never disagree. <see cref="SchemaVersion"/> changes when a field is renamed or removed.
/// </summary>
public sealed record RunReport(
    int SchemaVersion,
    DateTimeOffset GeneratedAt,
    string ClassName,
    string ProjectPath,
    string TargetFramework,
    RunSettings Settings,
    RunSummary Summary,
    string? OutputFile,
    string? Problem,
    IReadOnlyList<MethodAnalysis> Methods,
    IReadOnlyList<BatchOutcome> Batches,
    CoverageReport? Coverage,
    string? CoverageProblem)
{
    public const int CurrentSchemaVersion = 1;

    public static RunReport From(GenerateRequest request, GenerateResult result, DateTimeOffset generatedAt)
    {
        var rejected = result.Batches.SelectMany(b => b.Rejected).ToList();
        var summary = new RunSummary(
            Methods: result.Analysis.Methods.Count,
            Testable: result.Analysis.Methods.Count(m => m.Category == MethodCategory.Testable),
            NotTestable: result.Analysis.Methods.Count(m => m.Category == MethodCategory.NotTestable),
            Generated: result.Batches.Sum(b => b.Generated),
            Delivered: result.AcceptedTests,
            Rejected: Enum.GetValues<RejectionKind>()
                .Where(kind => kind != RejectionKind.Quarantined)
                .ToDictionary(kind => kind, kind => rejected.Count(r => r.Kind == kind)),
            Quarantined: result.Batches.Sum(b => b.Quarantined.Count),
            FixedWithoutLlm: result.Batches.Sum(b => b.FixedWithoutLlm),
            FixedByLlm: result.Batches.Sum(b => b.FixedByLlm),
            LlmFixRounds: result.Batches.Sum(b => b.FixRounds),
            GuardRejections: result.Batches.Sum(b => b.GuardRejections),
            InputTokens: result.InputTokens,
            OutputTokens: result.OutputTokens,
            BudgetReached: result.BudgetReached);

        var settings = new RunSettings(
            request.Llm.Provider,
            request.Llm.Model,
            request.Llm.Effort?.ToString(),
            request.BatchSize,
            request.MaxFixRounds,
            request.MaxTokens,
            request.Runs);

        var coverage = result.Coverage is { } c
            ? new CoverageReport(
                new Ratio(c.CoveredLines, c.TotalLines),
                new Ratio(c.CoveredBranches, c.TotalBranches),
                c.Methods.Select(m => new MethodCoverageReport(m.Method, new Ratio(m.CoveredLines, m.TotalLines), new Ratio(m.CoveredBranches, m.TotalBranches))).ToList())
            : null;

        return new RunReport(
            CurrentSchemaVersion,
            generatedAt,
            result.Analysis.ClassName,
            result.Analysis.ProjectPath,
            result.Analysis.TargetFramework,
            settings,
            summary,
            result.OutputFile,
            result.Problem,
            result.Analysis.Methods,
            result.Batches,
            coverage,
            result.CoverageProblem);
    }
}

public sealed record RunSettings(string Provider, string Model, string? Effort, int BatchSize, int MaxFixRounds, long MaxTokens, int Runs);

public sealed record RunSummary(
    int Methods,
    int Testable,
    int NotTestable,
    int Generated,
    int Delivered,
    IReadOnlyDictionary<RejectionKind, int> Rejected,
    int Quarantined,
    int FixedWithoutLlm,
    int FixedByLlm,
    int LlmFixRounds,
    int GuardRejections,
    long InputTokens,
    long OutputTokens,
    bool BudgetReached)
{
    public long TotalTokens => InputTokens + OutputTokens;
}

/// <summary>A count out of a total, with the rate when the total isn't zero.</summary>
public sealed record Ratio(int Covered, int Total)
{
    public double? Rate => Total == 0 ? null : Math.Round((double)Covered / Total, 4);
}

public sealed record CoverageReport(Ratio Lines, Ratio Branches, IReadOnlyList<MethodCoverageReport> Methods);

public sealed record MethodCoverageReport(string Method, Ratio Lines, Ratio Branches);
