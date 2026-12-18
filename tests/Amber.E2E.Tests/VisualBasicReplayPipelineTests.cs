using Amber.Core;
using Amber.Generation;
using Amber.Generation.Recording;
using Amber.Verification.Mutation;

namespace Amber.E2E.Tests;

/// <summary>
/// The pipeline on the Visual Basic sample with real model replies (Gemini free tier), replayed from tests/recordings:
/// the code under test is VB, the delivered tests are C#. Like <see cref="ReplayPipelineTests"/>, the expected counts
/// make this a regression test: a change to the VB prompts or the C# view fails here until the recordings are refreshed.
/// </summary>
[Trait("Category", "E2E")]
public class VisualBasicReplayPipelineTests
{
    [Theory]
    [InlineData("LegacyPayrollVB.Folha.FuncoesFolha", 27)] // a Module: static to C#, with ByRef and Optional parameters
    [InlineData("LegacyPayrollVB.Cadastro.CadastroDependentes", 19)] // a class with a late-bound call
    public async Task RecordedReplies_ProduceCSharpTestsThatCompileAndPass(string className, int expectedTests)
    {
        using var output = new TempDirectory();
        var settings = new LlmSettings();
        using var replay = new ReplayChatClient(settings, Repository.Recordings);

        var result = await new GenerationPipeline(replay).RunAsync(
            new GenerateRequest(Repository.LegacyPayrollVB, className, output.Path, settings, Coverage: false),
            TestContext.Current.CancellationToken);

        Assert.All(result.Batches, batch => Assert.Null(batch.Problem));
        Assert.NotNull(result.OutputFile);
        Assert.EndsWith(".cs", result.OutputFile, StringComparison.Ordinal);
        Assert.Equal(expectedTests, result.AcceptedTests);
        Assert.True(result.InputTokens > 0 && result.OutputTokens > 0, "Recordings carry the token usage of the original call.");
    }

    [Fact]
    public async Task Module_CoverageIsMeasuredBySourceLines_AndMutationIsSkipped()
    {
        using var output = new TempDirectory();
        var settings = new LlmSettings();
        using var replay = new ReplayChatClient(settings, Repository.Recordings);

        var result = await new GenerationPipeline(replay).RunAsync(
            new GenerateRequest(Repository.LegacyPayrollVB, "LegacyPayrollVB.Folha.FuncoesFolha", output.Path, settings, Mutation: true),
            TestContext.Current.CancellationToken);

        Assert.True(result.Coverage is not null, $"Coverage missing: {result.CoverageProblem}");
        Assert.DoesNotContain(result.Coverage.Methods, m => m.Method.Contains('$', StringComparison.Ordinal));
        var somar = Assert.Single(result.Coverage.Methods, m => m.Method.StartsWith("SomarAcimaDe(", StringComparison.Ordinal));
        Assert.True(somar.TotalLines > 0, "The lambda's line belongs to SomarAcimaDe.");
        Assert.Equal(somar.TotalLines, somar.CoveredLines);

        Assert.Null(result.Mutation);
        Assert.Equal(MutationRunner.VisualBasicSkipped, result.MutationProblem);
    }
}
