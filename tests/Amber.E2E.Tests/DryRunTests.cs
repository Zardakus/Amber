using Amber.Core;
using Amber.Generation;

namespace Amber.E2E.Tests;

[Trait("Category", "E2E")]
public class DryRunTests
{
    [Fact]
    public async Task DryRun_EstimatesThePromptsWithoutCallingTheModelOrWritingFiles()
    {
        var output = Path.Combine(Path.GetTempPath(), "amber-dry-run", Guid.NewGuid().ToString("N"));
        var request = new GenerateRequest(Repository.LegacyPayroll, "LegacyPayroll.Calculos.CalculadoraIrrf", output, new LlmSettings());

        var plan = await DryRun.RunAsync(request, TestContext.Current.CancellationToken);

        var batch = Assert.Single(plan.Batches);
        Assert.Equal(["CalcularImposto", "DescreverFaixa"], batch.Methods);

        // The recorded live run of this same prompt reported 1,204 input tokens.
        Assert.InRange(batch.EstimatedInputTokens, 600, 2400);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public async Task DryRun_OfAClassWithNothingTestable_HasNoBatches()
    {
        var request = new GenerateRequest(Repository.LegacyPayroll, "LegacyPayroll.Ponto.ControlePonto", "unused", new LlmSettings(), MethodName: "EhDiaUtil");

        var plan = await DryRun.RunAsync(request, TestContext.Current.CancellationToken);

        Assert.Empty(plan.Batches);
        Assert.Equal(0, plan.EstimatedInputTokens);
    }
}
