using System.Globalization;
using System.Text;
using Amber.Core;

namespace Amber.Reporting;

/// <summary>One class of an evaluation: its run report and how long it took, or why the run failed.</summary>
public sealed record EvaluationRun(string ClassName, RunReport? Report, TimeSpan Duration, string? Failure = null);

/// <summary>Detected mutants over valid ones, added up across classes.</summary>
public sealed record MutationTotals(int Detected, int Valid)
{
    public double? Rate => Valid == 0 ? null : Math.Round((double)Detected / Valid, 4);
}

/// <param name="Convergence">
/// Delivered tests over generated tests that assert something (trivial ones left out): the share of real tests that
/// ended up compiling and passing deterministically, after fixes when they needed them.
/// </param>
public sealed record EvaluationRow(
    string ClassName,
    int Methods,
    int Testable,
    int Generated,
    int Delivered,
    int Trivial,
    int Quarantined,
    int DidNotConverge,
    int FixedWithoutLlm,
    int FixedByLlm,
    int GuardRejections,
    Ratio? Lines,
    Ratio? Branches,
    MutationTotals? Mutation,
    long InputTokens,
    long OutputTokens,
    double Seconds,
    string? Problem)
{
    public double? Convergence => Generated - Trivial <= 0 ? null : Math.Round((double)Delivered / (Generated - Trivial), 4);

    public long TotalTokens => InputTokens + OutputTokens;
}

/// <summary>
/// The metrics of an evaluation run over several classes (the README's table): one row per class and a total.
/// Built from the same <see cref="RunReport"/>s that <c>amber generate</c> writes.
/// </summary>
public sealed record EvaluationReport(
    int SchemaVersion,
    DateTimeOffset GeneratedAt,
    string Provider,
    string Model,
    string LlmMode,
    IReadOnlyList<EvaluationRow> Classes,
    EvaluationRow Total)
{
    public const int CurrentSchemaVersion = 1;

    public static EvaluationReport From(IReadOnlyList<EvaluationRun> runs, string provider, string model, string llmMode, DateTimeOffset generatedAt)
    {
        var rows = runs.Select(Row).ToList();
        var measuredLines = rows.Where(r => r.Lines is not null).ToList();
        var measuredBranches = rows.Where(r => r.Branches is not null).ToList();
        var mutated = rows.Where(r => r.Mutation is not null).ToList();

        var total = new EvaluationRow(
            "Total",
            rows.Sum(r => r.Methods),
            rows.Sum(r => r.Testable),
            rows.Sum(r => r.Generated),
            rows.Sum(r => r.Delivered),
            rows.Sum(r => r.Trivial),
            rows.Sum(r => r.Quarantined),
            rows.Sum(r => r.DidNotConverge),
            rows.Sum(r => r.FixedWithoutLlm),
            rows.Sum(r => r.FixedByLlm),
            rows.Sum(r => r.GuardRejections),
            measuredLines.Count == 0 ? null : new Ratio(measuredLines.Sum(r => r.Lines!.Covered), measuredLines.Sum(r => r.Lines!.Total)),
            measuredBranches.Count == 0 ? null : new Ratio(measuredBranches.Sum(r => r.Branches!.Covered), measuredBranches.Sum(r => r.Branches!.Total)),
            mutated.Count == 0 ? null : new MutationTotals(mutated.Sum(r => r.Mutation!.Detected), mutated.Sum(r => r.Mutation!.Valid)),
            rows.Sum(r => r.InputTokens),
            rows.Sum(r => r.OutputTokens),
            Math.Round(rows.Sum(r => r.Seconds), 1),
            rows.Count(r => r.Problem is not null) is var failed and > 0 ? $"{failed} class(es) failed" : null);

        return new EvaluationReport(CurrentSchemaVersion, generatedAt, provider, model, llmMode, rows, total);
    }

    private static EvaluationRow Row(EvaluationRun run)
    {
        var seconds = Math.Round(run.Duration.TotalSeconds, 1);
        if (run.Report is not { } report)
        {
            return new EvaluationRow(run.ClassName, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, null, null, null, 0, 0, seconds, run.Failure ?? "no report");
        }

        var s = report.Summary;
        return new EvaluationRow(
            report.ClassName,
            s.Methods,
            s.Testable,
            s.Generated,
            s.Delivered,
            s.Rejected.GetValueOrDefault(RejectionKind.Trivial),
            s.Quarantined,
            s.Rejected.GetValueOrDefault(RejectionKind.DidNotConverge) + s.Rejected.GetValueOrDefault(RejectionKind.BudgetReached),
            s.FixedWithoutLlm,
            s.FixedByLlm,
            s.GuardRejections,
            report.Coverage?.Lines,
            report.Coverage?.Branches,
            report.Mutation is { } m ? new MutationTotals(m.Detected, m.Valid) : null,
            s.InputTokens,
            s.OutputTokens,
            seconds,
            report.OutputFile is null ? report.Problem ?? "no test was delivered" : null);
    }
}

/// <summary>Renders an <see cref="EvaluationReport"/> as the Markdown table the README shows.</summary>
public static class EvaluationMarkdownWriter
{
    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    public static string Write(EvaluationReport evaluation)
    {
        var md = new StringBuilder();
        md.Append("# Amber evaluation\n\n");
        md.Append(string.Create(s_invariant,
            $"Run on {evaluation.GeneratedAt:yyyy-MM-dd} with `{evaluation.Provider}` / `{evaluation.Model}` ({evaluation.LlmMode} model replies), {evaluation.Classes.Count} classes.\n\n"));

        md.Append("| Class | Testable methods | Tests generated | Delivered | Converged | Fixed without the LLM | Fixed by the LLM | Line coverage | Branch coverage | Mutation score | Tokens | Time |\n");
        md.Append("|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var row in evaluation.Classes)
        {
            Append(md, row, $"`{SimpleName(row.ClassName)}`");
        }

        Append(md, evaluation.Total, "**Total**");
        md.Append('\n');

        var t = evaluation.Total;
        md.Append(string.Create(s_invariant,
            $"Not delivered: {t.Trivial} trivial, {t.Quarantined} quarantined, {t.DidNotConverge} did not converge. "));
        md.Append("**Converged** is delivered tests over generated tests that assert something: how many real tests ended up compiling and passing deterministically, after fixes when they needed them. ");
        md.Append("Coverage and mutation score are of the classes' code by the delivered tests; methods Amber reports as not testable count as uncovered.\n");

        var failures = evaluation.Classes.Where(r => r.Problem is not null).ToList();
        if (failures.Count > 0)
        {
            md.Append("\nProblems:\n\n");
            foreach (var row in failures)
            {
                md.Append("- `").Append(SimpleName(row.ClassName)).Append("`: ").Append(row.Problem!.Replace('\n', ' ')).Append('\n');
            }
        }

        return md.ToString();
    }

    private static void Append(StringBuilder md, EvaluationRow row, string name) =>
        md.Append(string.Create(s_invariant,
            $"| {name} | {row.Testable}/{row.Methods} | {row.Generated} | {row.Delivered} | {Percent(row.Convergence)} | {row.FixedWithoutLlm} | {row.FixedByLlm} | {Percent(row.Lines?.Rate)} | {Percent(row.Branches?.Rate)} | {Percent(row.Mutation?.Rate)} | {row.TotalTokens:N0} | {Duration(row.Seconds)} |\n"));

    private static string SimpleName(string className) => className[(className.LastIndexOf('.') + 1)..];

    private static string Percent(double? rate) => rate is { } r ? string.Create(s_invariant, $"{r * 100:0.#}%") : "n/a";

    private static string Duration(double seconds) =>
        seconds < 60
            ? string.Create(s_invariant, $"{seconds:0}s")
            : string.Create(s_invariant, $"{(int)(seconds / 60)}m {seconds % 60:00}s");
}
