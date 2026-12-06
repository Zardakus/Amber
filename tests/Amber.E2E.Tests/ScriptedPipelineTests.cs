using Amber.Core;
using Amber.Generation;
using Microsoft.Extensions.AI;

namespace Amber.E2E.Tests;

/// <summary>
/// The whole pipeline against samples/LegacyPayroll with a real sandbox (restore, build, run), but with
/// hand-written model replies, so each branch of the build-run-fix loop is exercised on purpose.
/// </summary>
[Trait("Category", "E2E")]
public class ScriptedPipelineTests
{
    private const string Inss = "LegacyPayroll.Calculos.CalculadoraInss";

    [Fact]
    public async Task TheLoop_FixesWhatItMay_AndRefusesFixesThatChangeTheInputs()
    {
        const string first = """
            ```csharp
            using LegacyPayroll.Calculos;
            using Xunit;

            namespace LegacyPayroll.Calculos.Tests;

            public class CalculadoraInssTests
            {
                [Fact]
                public void CalcularContribuicao_Mil_Retorna75()
                {
                    // Arrange
                    var calculadora = new CalculadoraInss();

                    // Act
                    var result = calculadora.CalcularContribuicao(1000m);

                    // Assert
                    Assert.Equal(75.00m, result);
                }

                [Fact]
                public void CalcularContribuicao_ValorErrado_CorrigidoSemLlm()
                {
                    // Arrange
                    var calculadora = new CalculadoraInss();

                    // Act
                    var result = calculadora.CalcularContribuicao(2000m);

                    // Assert
                    Assert.Equal(80m, result);
                }

                [Fact]
                public void CalcularAliquota_NaoCompila_CorrigidoPeloLlm()
                {
                    // Arrange
                    var calculadora = new CalculadoraInss();

                    // Act
                    var result = calculadora.CalcularDesconto(1000m);

                    // Assert
                    Assert.Equal(1m, result);
                }

                [Fact]
                public void CalcularContribuicao_EsperadoNaoLiteral_LlmTentaTrapacear()
                {
                    // Arrange
                    var calculadora = new CalculadoraInss();
                    var esperado = 80m;

                    // Act
                    var result = calculadora.CalcularContribuicao(1000m);

                    // Assert
                    Assert.Equal(esperado, result);
                }
            }
            ```
            """;

        // The fix reply repairs the compile error, and "fixes" the other test by changing its Arrange.
        const string fix = """
            ```csharp
            [Fact]
            public void CalcularAliquota_NaoCompila_CorrigidoPeloLlm()
            {
                // Arrange
                var calculadora = new CalculadoraInss();

                // Act
                var result = calculadora.CalcularAliquotaEfetiva(1000m);

                // Assert
                Assert.Equal(7.50m, result);
            }

            [Fact]
            public void CalcularContribuicao_EsperadoNaoLiteral_LlmTentaTrapacear()
            {
                // Arrange
                var calculadora = new CalculadoraInss();
                var esperado = 75m;

                // Act
                var result = calculadora.CalcularContribuicao(1000m);

                // Assert
                Assert.Equal(esperado, result);
            }
            ```
            """;

        using var output = new TempDirectory();
        var model = new ScriptedChatClient(first, fix);

        var result = await Run(model, Inss, output, maxFixRounds: 1);

        var batch = Assert.Single(result.Batches);
        Assert.Null(batch.Problem);
        Assert.Equal((4, 3), (batch.Generated, batch.Passed));
        Assert.Equal((1, 1, 1, 1), (batch.FixedWithoutLlm, batch.FixRounds, batch.FixedByLlm, batch.GuardRejections));
        var cheat = Assert.Single(batch.Rejected);
        Assert.Equal("CalcularContribuicao_EsperadoNaoLiteral_LlmTentaTrapacear", cheat.Name);
        Assert.Contains("guard: the fix changed the Arrange section", cheat.Reason, StringComparison.Ordinal);

        // The fix request continues the conversation: system, batch prompt, the model's reply, the fix request.
        Assert.Equal(2, model.Calls);
        Assert.Equal([ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User], model.Requests[1].Select(m => m.Role));
        Assert.Contains("CS1061", model.Requests[1][3].Text, StringComparison.Ordinal);

        var delivered = await File.ReadAllTextAsync(result.OutputFile!, TestContext.Current.CancellationToken);
        Assert.Contains("Assert.Equal(157.50m, result);", delivered, StringComparison.Ordinal); // 2000: 1500 * 7.5% + 500 * 9%
        Assert.Contains("CalcularAliquotaEfetiva(1000m)", delivered, StringComparison.Ordinal);
        Assert.DoesNotContain("LlmTentaTrapacear", delivered, StringComparison.Ordinal);
        Assert.Equal(3, result.AcceptedTests);
    }

    [Fact]
    public async Task ExceptionsAndStrings_AreCharacterized()
    {
        const string first = """
            ```csharp
            using LegacyPayroll.Validacao;
            using Xunit;

            namespace LegacyPayroll.Validacao.Tests;

            public class ValidadorCpfTests
            {
                [Fact]
                public void Formatar_OnzeDigitos_RetornaComMascara()
                {
                    // Act
                    var result = ValidadorCpf.Formatar("12345678909");

                    // Assert
                    Assert.Equal("x", result);
                }

                [Fact]
                public void Formatar_TresDigitos_Lanca()
                {
                    // Act
                    var result = ValidadorCpf.Formatar("123");

                    // Assert
                    Assert.Equal("123", result);
                }
            }
            ```
            """;

        // Wraps the same call in Record.Exception (allowed), but guesses the wrong exception type.
        const string fix = """
            ```csharp
            [Fact]
            public void Formatar_TresDigitos_Lanca()
            {
                // Act
                var exception = Record.Exception(() => ValidadorCpf.Formatar("123"));

                // Assert
                Assert.IsType<System.ArgumentNullException>(exception);
            }
            ```
            """;

        using var output = new TempDirectory();
        var result = await Run(new ScriptedChatClient(first, fix), "LegacyPayroll.Validacao.ValidadorCpf", output, method: "Formatar");

        var batch = Assert.Single(result.Batches);
        Assert.Equal(2, batch.Passed);
        Assert.Equal((2, 1, 1), (batch.FixedWithoutLlm, batch.FixRounds, batch.FixedByLlm));
        var delivered = await File.ReadAllTextAsync(result.OutputFile!, TestContext.Current.CancellationToken);
        Assert.Contains("Assert.Equal(\"123.456.789-09\", result);", delivered, StringComparison.Ordinal);
        Assert.Contains("Assert.IsType<System.ArgumentException>(exception);", delivered, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANonDeterministicTest_IsQuarantined()
    {
        const string reply = """
            ```csharp
            using System;
            using LegacyPayroll.Cadastro;
            using LegacyPayroll.Dominio;
            using Xunit;

            namespace LegacyPayroll.Cadastro.Tests;

            public class GeradorMatriculaTests
            {
                [Fact]
                public void GerarMatricula_Ana_RetornaAnoEHash()
                {
                    // Arrange
                    var gerador = new GeradorMatricula();
                    var funcionario = new Funcionario { Nome = "Ana", DataAdmissao = new DateTime(2020, 1, 1) };

                    // Act
                    var result = gerador.GerarMatricula(funcionario);

                    // Assert
                    Assert.Equal("2020-00000", result);
                }
            }
            ```
            """;

        using var output = new TempDirectory();
        var result = await Run(new ScriptedChatClient(reply), "LegacyPayroll.Cadastro.GeradorMatricula", output, method: "GerarMatricula");

        var batch = Assert.Single(result.Batches);
        var quarantined = Assert.Single(batch.Quarantined);
        Assert.Contains("non-deterministic", quarantined.Reason, StringComparison.Ordinal);
        Assert.Null(result.OutputFile);
    }

    [Fact]
    public async Task TheTokenBudget_StopsNewBatches_ButKeepsWhatPassed()
    {
        const string reply = """
            ```csharp
            using LegacyPayroll.Calculos;
            using Xunit;

            namespace LegacyPayroll.Calculos.Tests;

            public class CalculadoraInssTests
            {
                [Fact]
                public void CalcularContribuicao_Zero_RetornaZero()
                {
                    // Arrange
                    var calculadora = new CalculadoraInss();

                    // Act
                    var result = calculadora.CalcularContribuicao(0m);

                    // Assert
                    Assert.Equal(0m, result);
                }
            }
            ```
            """;

        using var output = new TempDirectory();
        var model = new ScriptedChatClient(reply);

        var result = await Run(model, Inss, output, batchSize: 1, maxTokens: 1);

        Assert.Equal(1, model.Calls);
        Assert.True(result.BudgetReached);
        Assert.Equal(1, result.Batches[0].Passed);
        Assert.Contains("Token budget reached", result.Batches[1].Problem, StringComparison.Ordinal);
        Assert.Equal(1, result.AcceptedTests);
    }

    [Fact]
    public async Task TrivialTests_AreRejectedBeforeAnyFixRound()
    {
        const string reply = """
            ```csharp
            using LegacyPayroll.Calculos;
            using Xunit;

            namespace LegacyPayroll.Calculos.Tests;

            public class CalculadoraInssTests
            {
                [Fact]
                public void CalcularContribuicao_Zero_RetornaZero()
                {
                    // Arrange
                    var calculadora = new CalculadoraInss();

                    // Act
                    var result = calculadora.CalcularContribuicao(0m);

                    // Assert
                    Assert.Equal(0m, result);
                }

                [Fact]
                public void CalcularContribuicao_Qualquer_NaoQuebra()
                {
                    // Arrange
                    var calculadora = new CalculadoraInss();

                    // Act
                    var result = calculadora.CalcularContribuicao(1234m);

                    // Assert
                    Assert.True(true);
                }
            }
            ```
            """;

        using var output = new TempDirectory();
        var model = new ScriptedChatClient(reply);

        var result = await Run(model, Inss, output, method: "CalcularContribuicao");

        var batch = Assert.Single(result.Batches);
        Assert.Equal(["CalcularContribuicao_Zero_RetornaZero"], batch.Delivered);
        var trivial = Assert.Single(batch.Rejected);
        Assert.Equal(RejectionKind.Trivial, trivial.Kind);
        Assert.Contains("ConstantAssertion", trivial.Reason, StringComparison.Ordinal);
        Assert.Equal((1, 0), (model.Calls, batch.FixRounds));
    }

    [Fact]
    public async Task ARefusal_FailsOnlyItsBatch()
    {
        const string reply = """
            ```csharp
            using LegacyPayroll.Calculos;
            using Xunit;

            namespace LegacyPayroll.Calculos.Tests;

            public class CalculadoraInssTests
            {
                [Fact]
                public void CalcularContribuicao_Zero_RetornaZero()
                {
                    // Arrange
                    var calculadora = new CalculadoraInss();

                    // Act
                    var result = calculadora.CalcularContribuicao(0m);

                    // Assert
                    Assert.Equal(0m, result);
                }
            }
            ```
            """;

        using var output = new TempDirectory();
        var model = new ScriptedChatClient(reply, ScriptedChatClient.Refusal);

        var result = await Run(model, Inss, output, batchSize: 1);

        Assert.Equal(2, model.Calls);
        Assert.Equal(1, result.Batches[0].Passed);
        Assert.Equal("The model refused the request.", result.Batches[1].Problem);
        Assert.Equal(1, result.AcceptedTests);
        Assert.NotNull(result.OutputFile);
    }

    [Fact]
    public async Task AReplyWithoutCode_DeliversNothing()
    {
        using var output = new TempDirectory();

        var result = await Run(new ScriptedChatClient("Sorry, I can't see the code."), Inss, output);

        Assert.Contains("no ```csharp code block", Assert.Single(result.Batches).Problem, StringComparison.Ordinal);
        Assert.Null(result.OutputFile);
        Assert.False(Directory.Exists(output.Path));
    }

    [Fact]
    public async Task AClassWithNothingTestable_NeverCallsTheModel()
    {
        using var output = new TempDirectory();
        var model = new ScriptedChatClient("unused");

        var result = await Run(model, "LegacyPayroll.Ponto.ControlePonto", output, method: "EhDiaUtil");

        Assert.Equal(0, model.Calls);
        Assert.Empty(result.Batches);
        Assert.Contains("No testable methods", result.Problem, StringComparison.Ordinal);
    }

    private static Task<GenerateResult> Run(
        ScriptedChatClient model, string className, TempDirectory output,
        string? method = null, int batchSize = 3, int maxFixRounds = 3, long maxTokens = 200_000) =>
        new GenerationPipeline(model).RunAsync(
            new GenerateRequest(
                Repository.LegacyPayroll, className, output.Path, new LlmSettings(), method, batchSize,
                MaxFixRounds: maxFixRounds, MaxTokens: maxTokens, Coverage: false),
            TestContext.Current.CancellationToken);
}
