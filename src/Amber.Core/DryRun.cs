using Amber.Analysis;
using Amber.Generation;

namespace Amber.Core;

/// <param name="PromptCharacters">Size of the batch's first request (system and batch prompt).</param>
/// <param name="EstimatedInputTokens">A rough estimate: about 4 characters per token for code and English.</param>
public sealed record DryRunBatch(int Number, IReadOnlyList<string> Methods, int PromptCharacters, int EstimatedInputTokens);

public sealed record DryRunResult(ClassAnalysis Analysis, IReadOnlyList<DryRunBatch> Batches)
{
    public int EstimatedInputTokens => Batches.Sum(b => b.EstimatedInputTokens);
}

/// <summary>
/// <c>amber generate --dry-run</c>: the analysis and the exact prompts of a run, with a token estimate, without
/// calling the LLM (so no API key is needed) and without building a sandbox.
/// </summary>
public static class DryRun
{
    private const int CharactersPerToken = 4;

    public static async Task<DryRunResult> RunAsync(GenerateRequest request, CancellationToken cancellationToken = default)
    {
        var (_, target) = await ProjectAnalysis.LoadAndAnalyzeAsync(
            new AnalyzeRequest(request.ProjectPath, request.ClassName, request.MethodName, request.RulesPath),
            cancellationToken).ConfigureAwait(false);

        var batches = target.TestableMethodNames
            .Chunk(Math.Max(1, request.BatchSize))
            .Select((methods, i) =>
            {
                var characters = PromptBuilder.Build(target, target.BuildContext(methods)).Sum(m => m.Text.Length);
                return new DryRunBatch(i + 1, methods, characters, (characters + CharactersPerToken - 1) / CharactersPerToken);
            })
            .ToList();

        return new DryRunResult(target.Result, batches);
    }
}
