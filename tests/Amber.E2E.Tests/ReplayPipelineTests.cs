using Amber.Core;
using Amber.Generation;
using Amber.Generation.Recording;

namespace Amber.E2E.Tests;

/// <summary>
/// The pipeline with real model replies (Gemini free tier), replayed from tests/recordings (no API key, no cost).
/// The expected counts make this a regression test of the pipeline too: same replies, same tests delivered.
/// If a prompt or the default model settings change, these fail until the recordings are refreshed with
/// <c>AMBER_LLM_MODE=record</c>: a new prompt must be checked against a new reply.
/// </summary>
[Trait("Category", "E2E")]
public class ReplayPipelineTests
{
    [Theory]
    [InlineData("LegacyPayroll.Calculos.CalculadoraInss", 13)]
    [InlineData("LegacyPayroll.Calculos.CalculadoraIrrf", 13)]
    [InlineData("LegacyPayroll.Ferias.ServicoFerias", 16)]
    [InlineData("LegacyPayroll.Validacao.ValidadorCpf", 17)]
    [InlineData("LegacyPayroll.Cadastro.GeradorMatricula", 5)]
    [InlineData("LegacyPayroll.Exportacao.ExportadorFolha", 6)]
    [InlineData("LegacyPayroll.Ponto.ControlePonto", 6)]
    public async Task RecordedReplies_ProduceTestsThatCompileAndPass(string className, int expectedTests)
    {
        using var output = new TempDirectory();
        var settings = new LlmSettings();
        using var replay = new ReplayChatClient(settings, Repository.Recordings);

        var result = await new GenerationPipeline(replay).RunAsync(
            new GenerateRequest(Repository.LegacyPayroll, className, output.Path, settings, Coverage: false),
            TestContext.Current.CancellationToken);

        Assert.All(result.Batches, batch => Assert.Null(batch.Problem));
        Assert.NotNull(result.OutputFile);
        Assert.Equal(expectedTests, result.AcceptedTests);
        Assert.True(result.InputTokens > 0 && result.OutputTokens > 0, "Recordings carry the token usage of the original call.");
    }

    [Fact]
    public async Task Coverage_IsMeasuredOnTheDeliveredTests()
    {
        using var output = new TempDirectory();
        var settings = new LlmSettings();
        using var replay = new ReplayChatClient(settings, Repository.Recordings);

        var result = await new GenerationPipeline(replay).RunAsync(
            new GenerateRequest(Repository.LegacyPayroll, "LegacyPayroll.Ponto.ControlePonto", output.Path, settings),
            TestContext.Current.CancellationToken);

        Assert.True(result.Coverage is not null, $"Coverage missing: {result.CoverageProblem}");
        var calcular = Assert.Single(result.Coverage.Methods, m => m.Method.StartsWith("CalcularHorasExtras(", StringComparison.Ordinal));
        Assert.Equal(calcular.TotalLines, calcular.CoveredLines);
        var registrar = Assert.Single(result.Coverage.Methods, m => m.Method.StartsWith("RegistrarEntrada(", StringComparison.Ordinal));
        Assert.Equal(0, registrar.CoveredLines); // not testable: it reads the clock, so no test calls it
    }

    [Fact]
    public async Task Mutation_FindsBehaviorTheDeliveredTestsDoNotPinDown()
    {
        using var output = new TempDirectory();
        var settings = new LlmSettings();
        using var replay = new ReplayChatClient(settings, Repository.Recordings);

        var result = await new GenerationPipeline(replay).RunAsync(
            new GenerateRequest(Repository.LegacyPayroll, "LegacyPayroll.Ferias.ServicoFerias", output.Path, settings, Coverage: false, Mutation: true),
            TestContext.Current.CancellationToken);

        Assert.True(result.Mutation is not null, $"Mutation score missing: {result.MutationProblem}");
        Assert.InRange(result.Mutation.Detected, 1, result.Mutation.Valid - 1);

        // The recorded tests cover every line, yet none sits on the boundary of the first absence bracket.
        Assert.Contains(result.Mutation.Survivors, s => s.Original == "faltas <= 14" && s.Replacement == "faltas < 14");
    }
}
