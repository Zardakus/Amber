using Amber.Core;
using Amber.Generation;
using Amber.Generation.Recording;

namespace Amber.E2E.Tests;

/// <summary>
/// The pipeline with real model replies, replayed from tests/recordings (no API key, no cost).
/// If a prompt or the default model settings change, these fail until the recordings are refreshed with
/// <c>AMBER_LLM_MODE=record</c>: a new prompt must be checked against a new reply.
/// </summary>
[Trait("Category", "E2E")]
public class ReplayPipelineTests
{
    [Theory]
    [InlineData("LegacyPayroll.Calculos.CalculadoraInss")]
    [InlineData("LegacyPayroll.Ferias.ServicoFerias")]
    public async Task RecordedReplies_ProduceTestsThatCompileAndPass(string className)
    {
        using var output = new TempDirectory();
        var settings = new LlmSettings();
        using var replay = new ReplayChatClient(settings, Repository.Recordings);

        var result = await new GenerationPipeline(replay).RunAsync(
            new GenerateRequest(Repository.LegacyPayroll, className, output.Path, settings),
            TestContext.Current.CancellationToken);

        Assert.All(result.Batches, batch => Assert.Null(batch.Problem));
        Assert.NotNull(result.OutputFile);
        Assert.True(result.AcceptedTests > 0, "Expected at least one delivered test.");
        Assert.True(result.InputTokens > 0 && result.OutputTokens > 0, "Recordings carry the token usage of the original call.");
    }
}
