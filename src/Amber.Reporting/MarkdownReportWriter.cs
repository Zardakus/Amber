using System.Globalization;
using System.Text;
using Amber.Analysis;
using Amber.Core;

namespace Amber.Reporting;

/// <summary>The human-readable report. Rendered from the same <see cref="RunReport"/> as the JSON one.</summary>
public static class MarkdownReportWriter
{
    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    public static string Write(RunReport report)
    {
        var md = new StringBuilder();
        var s = report.Summary;

        md.Append("# Amber report: `").Append(report.ClassName).Append("`\n\n");
        md.Append(string.Create(s_invariant, $"Generated {report.GeneratedAt:yyyy-MM-dd HH:mm} UTC with `{report.Settings.Provider}` / `{report.Settings.Model}`"))
            .Append(report.Settings.Effort is { } effort ? $" (effort {effort})" : string.Empty)
            .Append(", target framework `").Append(report.TargetFramework).Append("`, ").Append(report.Language).Append(" code under test.\n\n");

        if (report.OutputFile is { } output)
        {
            md.Append("Delivered: `").Append(Path.GetFileName(output)).Append("`, ").Append(s.Delivered).Append(" tests, all passing ")
                .Append(report.Settings.Runs).Append(report.Settings.Runs == 1 ? " time.\n\n" : " times (the last under another culture).\n\n");
        }
        else
        {
            md.Append("**No test was delivered**: ").Append(Escape(report.Problem ?? "unknown reason")).Append("\n\n");
        }

        md.Append("## Summary\n\n| | |\n|---|---|\n");
        Row(md, "Methods", $"{s.Methods} ({s.Testable} testable, {s.NotTestable} not testable without refactoring)");
        Row(md, "Tests", $"{s.Generated} generated, **{s.Delivered} delivered**");
        Row(md, "Fixed without the LLM", $"{s.FixedWithoutLlm} assertion(s), from the observed value");
        Row(md, "LLM fix rounds", $"{s.LlmFixRounds} ({s.FixedByLlm} test(s) fixed, {s.GuardRejections} fix(es) refused by the Arrange/Act guard)");
        Row(md, "Rejected", RejectedSummary(s));
        Row(md, "Quarantined", s.Quarantined.ToString(s_invariant));
        Row(md, "Coverage", report.Coverage is { } c
            ? $"lines {Percent(c.Lines)}, branches {Percent(c.Branches)}"
            : $"not available: {report.CoverageProblem}");
        if (report.Mutation is not null || report.Settings.Mutation)
        {
            Row(md, "Mutation score", report.Mutation is { } m
                ? $"{MutationScore(m)} ({m.Detected} of {m.Valid} mutants detected)"
                : $"not available: {report.MutationProblem}");
        }

        Row(md, "Tokens", string.Create(s_invariant, $"{s.InputTokens:N0} in, {s.OutputTokens:N0} out ({s.TotalTokens:N0} of {report.Settings.MaxTokens:N0} budget)")
            + (s.BudgetReached ? " **budget reached**" : string.Empty));
        md.Append('\n');

        WriteMethods(md, report.Methods);
        WriteBatches(md, report.Batches);
        WriteCoverage(md, report.Coverage);
        WriteMutation(md, report.Mutation);
        return md.ToString();
    }

    /// <summary>The methods' classification; a Warnings column only when some method has warnings (late binding).</summary>
    private static void WriteMethods(StringBuilder md, IReadOnlyList<MethodAnalysis> methods)
    {
        var warnings = methods.Any(m => m.Warnings.Count > 0);
        md.Append(warnings
            ? "## Methods\n\n| Method | Testable | Why not | Warnings |\n|---|---|---|---|\n"
            : "## Methods\n\n| Method | Testable | Why not |\n|---|---|---|\n");
        foreach (var method in methods)
        {
            var why = method.Findings.Count == 0
                ? string.Empty
                : string.Join("<br>", method.Findings.Select(f =>
                    $"{f.RuleId}: `{f.Symbol}`" + (f.Location is { } l ? $" at `{l}`" : string.Empty) + Via(f.Via)));
            md.Append("| `").Append(Escape(method.Signature)).Append("` | ")
                .Append(method.Category == MethodCategory.Testable ? "yes" : "**no**").Append(" | ")
                .Append(Escape(why)).Append(" |");
            if (warnings)
            {
                var seen = string.Join("<br>", method.Warnings.Select(w =>
                    $"{w.Kind}: `{w.Code}`" + (w.Location is { } l ? $" at `{l}`" : string.Empty) + Via(w.Via)));
                md.Append(' ').Append(Escape(seen)).Append(" |");
            }

            md.Append('\n');
        }

        md.Append('\n');
    }

    private static string Via(IReadOnlyList<string> via) =>
        via.Count > 0 ? $" (via {string.Join(" → ", via)})" : string.Empty;

    private static void WriteBatches(StringBuilder md, IReadOnlyList<BatchOutcome> batches)
    {
        foreach (var batch in batches)
        {
            md.Append("## Batch ").Append(batch.Number).Append(": ").Append(string.Join(", ", batch.Methods.Select(m => $"`{m}`"))).Append("\n\n");
            if (batch.Problem is not null)
            {
                md.Append("**No tests**: ").Append(Escape(batch.Problem)).Append("\n\n");
            }

            md.Append(string.Create(s_invariant,
                $"{batch.Generated} generated, {batch.Passed} delivered. {batch.FixedWithoutLlm} assertion(s) fixed without the LLM, {batch.FixRounds} LLM fix round(s), {batch.GuardRejections} fix(es) refused by the guard. Tokens: {batch.InputTokens:N0} in, {batch.OutputTokens:N0} out.\n\n"));

            var notDelivered = batch.Rejected.Concat(batch.Quarantined).ToList();
            if (notDelivered.Count > 0)
            {
                md.Append("| Test | Outcome | Reason |\n|---|---|---|\n");
                foreach (var test in notDelivered)
                {
                    md.Append("| `").Append(test.Name).Append("` | ").Append(Describe(test.Kind)).Append(" | ").Append(Escape(test.Reason)).Append(" |\n");
                }

                md.Append('\n');
            }

            if (batch.Delivered.Count > 0)
            {
                md.Append("<details><summary>Delivered tests</summary>\n\n");
                foreach (var name in batch.Delivered)
                {
                    md.Append("- `").Append(name).Append("`\n");
                }

                md.Append("\n</details>\n\n");
            }
        }
    }

    private static void WriteCoverage(StringBuilder md, CoverageReport? coverage)
    {
        if (coverage is null || coverage.Methods.Count == 0)
        {
            return;
        }

        md.Append("## Coverage by method\n\nMeasured with coverlet on the delivered tests. Informational: it does not gate anything.\n\n");
        md.Append("| Method | Lines | Branches |\n|---|---|---|\n");
        foreach (var method in coverage.Methods)
        {
            md.Append("| `").Append(Escape(method.Method)).Append("` | ").Append(Percent(method.Lines)).Append(" | ").Append(Percent(method.Branches)).Append(" |\n");
        }

        md.Append('\n');
    }

    private static void WriteMutation(StringBuilder md, MutationReport? mutation)
    {
        if (mutation is null)
        {
            return;
        }

        md.Append("## Mutation testing\n\n");
        md.Append(string.Create(s_invariant,
            $"Stryker.NET changed the class's code in {mutation.Valid} ways that compile. The delivered tests detected {mutation.Detected} ({mutation.Killed} failed, {mutation.Timeout} timed out). Informational: it does not gate anything.\n\n"));
        if (mutation.Survivors.Count == 0)
        {
            return;
        }

        md.Append("Changes no test noticed, that is, behavior the tests don't pin down:\n\n");
        md.Append("| Line | Mutation | Original | Replaced by | Tested |\n|---|---|---|---|---|\n");
        foreach (var survivor in mutation.Survivors)
        {
            md.Append("| ").Append(survivor.Line.ToString(s_invariant)).Append(" | ").Append(Escape(survivor.Mutator))
                .Append(" | ").Append(Code(survivor.Original)).Append(" | ").Append(Code(survivor.Replacement))
                .Append(" | ").Append(survivor.Covered ? "yes" : "no test runs it").Append(" |\n");
        }

        md.Append('\n');
    }

    private static string MutationScore(MutationReport mutation) =>
        mutation.Score is { } score ? string.Create(s_invariant, $"{score * 100:0.#}%") : "n/a";

    /// <summary>Inline code in a table cell; backticks inside the code would end it early.</summary>
    private static string Code(string code) =>
        code.Length == 0 ? string.Empty : "`" + Escape(code.Replace('`', '\'')) + "`";

    private static string RejectedSummary(RunSummary s)
    {
        var parts = s.Rejected.Where(r => r.Value > 0).Select(r => $"{r.Value} {Describe(r.Key)}").ToList();
        return parts.Count == 0 ? "0" : $"{s.Rejected.Values.Sum()} ({string.Join(", ", parts)})";
    }

    private static string Describe(RejectionKind kind) => kind switch
    {
        RejectionKind.Trivial => "trivial",
        RejectionKind.DidNotConverge => "did not converge",
        RejectionKind.BudgetReached => "budget reached",
        RejectionKind.Quarantined => "quarantined",
        _ => "not run",
    };

    private static string Percent(Ratio ratio) =>
        ratio.Rate is { } rate ? string.Create(s_invariant, $"{rate * 100:0.#}% ({ratio.Covered}/{ratio.Total})") : "n/a";

    private static void Row(StringBuilder md, string label, string value) =>
        md.Append("| ").Append(label).Append(" | ").Append(Escape(value)).Append(" |\n");

    /// <summary>Keeps table cells intact: pipes would split them and newlines would end the row.</summary>
    private static string Escape(string text) =>
        text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
}
