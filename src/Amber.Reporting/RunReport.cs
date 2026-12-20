using Amber.Analysis;
using Amber.Core;
using Amber.Verification.Mutation;

namespace Amber.Reporting;

/// <summary>
/// Everything a run produced, in the shape of the JSON report. The Markdown report is rendered from the same model,
/// so the two never disagree. <see cref="SchemaVersion"/> changes with the shape: 2 added <see cref="Language"/> and
/// each method's <c>warnings</c>.
/// </summary>
/// <param name="Language">The language of the class under test, as Roslyn names it: <c>C#</c> or <c>Visual Basic</c>.</param>
public sealed record RunReport(
    int SchemaVersion,
    DateTimeOffset GeneratedAt,
    string ClassName,
    string Language,
    string ProjectPath,
    string TargetFramework,
    RunSettings Settings,
    RunSummary Summary,
    string? OutputFile,
    string? Problem,
    IReadOnlyList<MethodAnalysis> Methods,
    IReadOnlyList<BatchOutcome> Batches,
    CoverageReport? Coverage,
    string? CoverageProblem,
    MutationReport? Mutation,
    string? MutationProblem)
{
    public const int CurrentSchemaVersion = 2;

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
            request.Runs,
            request.Coverage,
            request.Mutation);

        var coverage = result.Coverage is { } c
            ? new CoverageReport(
                new Ratio(c.CoveredLines, c.TotalLines),
                new Ratio(c.CoveredBranches, c.TotalBranches),
                c.Methods.Select(m => new MethodCoverageReport(m.Method, new Ratio(m.CoveredLines, m.TotalLines), new Ratio(m.CoveredBranches, m.TotalBranches))).ToList())
            : null;

        var mutation = result.Mutation is { } m
            ? new MutationReport(
                m.Detected, m.Valid, m.Score is { } score ? Math.Round(score, 4) : null,
                m.Killed, m.Timeout, m.Survived, m.NoCoverage, m.CompileErrors, m.Survivors)
            : null;

        return new RunReport(
            CurrentSchemaVersion,
            generatedAt,
            result.Analysis.ClassName,
            result.Analysis.Language,
            result.Analysis.ProjectPath,
            result.Analysis.TargetFramework,
            settings,
            summary,
            result.OutputFile,
            result.Problem,
            result.Analysis.Methods,
            result.Batches,
            coverage,
            result.CoverageProblem,
            mutation,
            result.MutationProblem);
    }
}

public sealed record RunSettings(
    string Provider, string Model, string? Effort, int BatchSize, int MaxFixRounds, long MaxTokens, int Runs, bool Coverage, bool Mutation);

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

/// <summary>Stryker.NET's result: <see cref="Score"/> is detected (killed or timed out) over valid mutants.</summary>
public sealed record MutationReport(
    int Detected,
    int Valid,
    double? Score,
    int Killed,
    int Timeout,
    int Survived,
    int NoCoverage,
    int CompileErrors,
    IReadOnlyList<SurvivingMutant> Survivors);
