using System.Globalization;
using System.Text;
using Amber.Analysis;
using Amber.Core;

namespace Amber.Cli.Output;

/// <summary>Console summary of <c>amber generate</c>. The details are in the Markdown and JSON reports.</summary>
internal static class TextGenerateWriter
{
    public static string Write(GenerateResult result, string currentDirectory, IReadOnlyList<string> reports)
    {
        var text = new StringBuilder();
        var analysis = result.Analysis;
        var notTestable = analysis.Methods.Where(m => m.Category == MethodCategory.NotTestable).ToList();

        text.AppendLine();
        text.AppendLine($"Class    {analysis.ClassName}");
        text.AppendLine($"Methods  {analysis.Methods.Count} ({analysis.Methods.Count - notTestable.Count} testable, {notTestable.Count} not testable)");
        foreach (var method in notTestable)
        {
            var reason = method.Findings.FirstOrDefault() is { } finding ? $"{finding.RuleId}: {finding.Symbol}" : "not testable";
            text.AppendLine($"  skipped {method.Name} ({reason})");
        }

        foreach (var batch in result.Batches)
        {
            text.AppendLine();
            text.AppendLine($"Batch {batch.Number}: {string.Join(", ", batch.Methods)}");
            if (batch.Problem is not null)
            {
                text.AppendLine($"  no tests: {batch.Problem}");
            }
            else
            {
                text.AppendLine($"  generated {batch.Generated}, delivered {batch.Passed}");
                text.AppendLine($"  fixed without the LLM: {batch.FixedWithoutLlm} assertion(s); LLM fix rounds: {batch.FixRounds} ({batch.FixedByLlm} test(s) fixed, {batch.GuardRejections} fix(es) refused by the guard)");
            }

            foreach (var quarantined in batch.Quarantined)
            {
                text.AppendLine($"  quarantined {quarantined.Name}: {quarantined.Reason}");
            }

            foreach (var rejected in batch.Rejected)
            {
                text.AppendLine($"  rejected {rejected.Name}: {rejected.Reason}");
            }
        }

        text.AppendLine();
        text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"Tokens   {result.InputTokens:N0} in, {result.OutputTokens:N0} out"));
        if (result.BudgetReached)
        {
            text.AppendLine("Budget   reached: some batches or fixes were not attempted (raise --max-tokens).");
        }

        text.AppendLine(result.Coverage is { } coverage
            ? string.Create(CultureInfo.InvariantCulture, $"Coverage lines {coverage.LineRate * 100:0.#}% ({coverage.CoveredLines}/{coverage.TotalLines}), branches {(coverage.BranchRate is { } b ? $"{b * 100:0.#}%" : "n/a")} ({coverage.CoveredBranches}/{coverage.TotalBranches})")
            : $"Coverage not available: {result.CoverageProblem}");

        if (result.OutputFile is { } file)
        {
            text.AppendLine($"Output   {Relative(currentDirectory, file)} ({result.AcceptedTests} tests, all passing)");
        }
        else
        {
            text.AppendLine($"Output   none: {result.Problem}");
        }

        text.AppendLine($"Report   {string.Join(", ", reports.Select(r => Relative(currentDirectory, r)))}");

        if (result.SandboxDirectory is { } sandbox)
        {
            text.AppendLine($"Sandbox  {sandbox}");
        }

        return text.ToString();
    }

    private static string Relative(string currentDirectory, string path) =>
        Path.GetRelativePath(currentDirectory, path).Replace('\\', '/');
}
