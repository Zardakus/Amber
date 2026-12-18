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
        WriteClass(text, result.Analysis);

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
            ? $"Coverage lines {Percent(coverage.LineRate)} ({coverage.CoveredLines}/{coverage.TotalLines}), branches {Percent(coverage.BranchRate)} ({coverage.CoveredBranches}/{coverage.TotalBranches})"
            : $"Coverage not available: {result.CoverageProblem}");

        if (result.Mutation is { } mutation)
        {
            text.AppendLine($"Mutation {Percent(mutation.Score)} ({mutation.Detected} of {mutation.Valid} mutants detected; the report lists the {mutation.Survivors.Count} undetected)");
        }
        else if (result.MutationProblem is { } problem)
        {
            text.AppendLine($"Mutation not available: {problem}");
        }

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

    /// <summary>What <c>--dry-run</c> found: the class, the batches and their estimated prompt size. Nothing was sent.</summary>
    public static string WriteDryRun(DryRunResult plan, GenerateRequest request)
    {
        var text = new StringBuilder();
        WriteClass(text, plan.Analysis);
        text.AppendLine();
        foreach (var batch in plan.Batches)
        {
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"Batch {batch.Number}: {string.Join(", ", batch.Methods)}  ~{batch.EstimatedInputTokens:N0} input tokens ({batch.PromptCharacters:N0} characters)"));
        }

        text.AppendLine();
        text.AppendLine(plan.Batches.Count == 0
            ? "Nothing to generate: no method is testable."
            : string.Create(CultureInfo.InvariantCulture,
                $"Estimate ~{plan.EstimatedInputTokens:N0} input tokens for the first request of each batch (budget {request.MaxTokens:N0}). Replies and fix rounds add to it."));
        text.AppendLine($"Dry run with {request.Llm.Provider} / {request.Llm.Model}: the LLM was not called and nothing was written.");
        return text.ToString();
    }

    private static void WriteClass(StringBuilder text, ClassAnalysis analysis)
    {
        var notTestable = analysis.Methods.Where(m => m.Category == MethodCategory.NotTestable).ToList();
        text.AppendLine();
        text.AppendLine(analysis.Language == "C#" ? $"Class    {analysis.ClassName}" : $"Class    {analysis.ClassName} ({analysis.Language}; the tests are C#)");
        text.AppendLine($"Methods  {analysis.Methods.Count} ({analysis.Methods.Count - notTestable.Count} testable, {notTestable.Count} not testable)");
        foreach (var method in notTestable)
        {
            var reason = method.Findings.FirstOrDefault() is { } finding ? $"{finding.RuleId}: {finding.Symbol}" : "not testable";
            text.AppendLine($"  skipped {method.Name} ({reason})");
        }
    }

    /// <summary>Always with a dot, like the report: the console output is copied into issues and docs.</summary>
    private static string Percent(double? rate) =>
        rate is { } r ? string.Create(CultureInfo.InvariantCulture, $"{r * 100:0.#}%") : "n/a";

    private static string Relative(string currentDirectory, string path) =>
        Path.GetRelativePath(currentDirectory, path).Replace('\\', '/');
}
