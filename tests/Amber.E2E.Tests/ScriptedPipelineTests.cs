using Amber.Core;
using Amber.Generation;

namespace Amber.E2E.Tests;

/// <summary>
/// The whole pipeline against samples/LegacyPayroll with a real sandbox (restore, build, run),
/// but with a hand-written model reply, so each pipeline branch is exercised on purpose.
/// </summary>
[Trait("Category", "E2E")]
public class ScriptedPipelineTests
{
    private const string MixedReply = """
        Here are the tests.

        ```csharp
        using LegacyPayroll.Calculos;
        using Xunit;

        namespace LegacyPayroll.Calculos.Tests;

        public class CalculadoraInssTests
        {
            [Fact]
            public void CalcularContribuicao_SalarioDeMil_Retorna75()
            {
                // Arrange
                var calculadora = new CalculadoraInss();

                // Act
                var result = calculadora.CalcularContribuicao(1000m);

                // Assert
                Assert.Equal(75.00m, result);
            }

            [Fact]
            public void CalcularContribuicao_ValorErrado_Falha()
            {
                // Arrange
                var calculadora = new CalculadoraInss();

                // Act
                var result = calculadora.CalcularContribuicao(1000m);

                // Assert
                Assert.Equal(80m, result);
            }

            [Fact]
            public void CalcularContribuicao_MetodoInexistente_NaoCompila()
            {
                // Arrange
                var calculadora = new CalculadoraInss();

                // Act
                var result = calculadora.CalcularDesconto(1000m);

                // Assert
                Assert.Equal(1m, result);
            }
        }
        ```
        """;

    [Fact]
    public async Task OnlyTheTestThatCompilesAndPasses_IsDelivered()
    {
        using var output = new TempDirectory();
        var model = new ScriptedChatClient(MixedReply);

        var result = await new GenerationPipeline(model).RunAsync(
            new GenerateRequest(Repository.LegacyPayroll, "LegacyPayroll.Calculos.CalculadoraInss", output.Path, new LlmSettings()),
            TestContext.Current.CancellationToken);

        Assert.Equal(1, model.Calls);
        var batch = Assert.Single(result.Batches);
        Assert.Equal((3, 2, 1), (batch.Generated, batch.Compiled, batch.Passed));
        Assert.Contains(batch.Rejected, r => r.Name == "CalcularContribuicao_MetodoInexistente_NaoCompila" && r.Reason.Contains("CS1061", StringComparison.Ordinal));
        Assert.Contains(batch.Rejected, r => r.Name == "CalcularContribuicao_ValorErrado_Falha" && r.Reason.Contains("Actual:   75", StringComparison.Ordinal));

        Assert.NotNull(result.OutputFile);
        Assert.Equal(1, result.AcceptedTests);
        Assert.Equal("CalculadoraInssTests.cs", Path.GetFileName(result.OutputFile));
        var delivered = await File.ReadAllTextAsync(result.OutputFile, TestContext.Current.CancellationToken);
        Assert.Contains("public class CalculadoraInssTests", delivered, StringComparison.Ordinal);
        Assert.Contains("CalcularContribuicao_SalarioDeMil_Retorna75", delivered, StringComparison.Ordinal);
        Assert.DoesNotContain("ValorErrado", delivered, StringComparison.Ordinal);
        Assert.DoesNotContain("_Batch", delivered, StringComparison.Ordinal);
        Assert.Equal((1000, 500), (result.InputTokens, result.OutputTokens));
    }

    [Fact]
    public async Task AReplyWithoutCode_DeliversNothing()
    {
        using var output = new TempDirectory();

        var result = await new GenerationPipeline(new ScriptedChatClient("Sorry, I can't see the code.")).RunAsync(
            new GenerateRequest(Repository.LegacyPayroll, "LegacyPayroll.Calculos.CalculadoraInss", output.Path, new LlmSettings()),
            TestContext.Current.CancellationToken);

        Assert.Contains("no ```csharp code block", Assert.Single(result.Batches).Problem, StringComparison.Ordinal);
        Assert.Null(result.OutputFile);
        Assert.False(Directory.Exists(output.Path));
    }

    [Fact]
    public async Task AClassWithNothingTestable_NeverCallsTheModel()
    {
        using var output = new TempDirectory();
        var model = new ScriptedChatClient(MixedReply);

        var result = await new GenerationPipeline(model).RunAsync(
            new GenerateRequest(Repository.LegacyPayroll, "LegacyPayroll.Ponto.ControlePonto", output.Path, new LlmSettings(), MethodName: "EhDiaUtil"),
            TestContext.Current.CancellationToken);

        Assert.Equal(0, model.Calls);
        Assert.Empty(result.Batches);
        Assert.Contains("No testable methods", result.Problem, StringComparison.Ordinal);
    }
}
