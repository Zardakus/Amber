using Amber.Core;
using Amber.Generation;
using Amber.Verification.Mutation;

namespace Amber.E2E.Tests;

/// <summary>
/// The pipeline against samples/LegacyPayrollVB with hand-written C# replies: the sandbox builds against the
/// .vbproj, and the C# calls the prompt's C# view promises (a module, ref, a default property as an indexer,
/// get_/set_ for a property with parameters) compile and run.
/// </summary>
[Trait("Category", "E2E")]
public class VisualBasicScriptedPipelineTests
{
    private const string Funcoes = """
        ```csharp
        using LegacyPayrollVB.Folha;
        using Xunit;

        namespace LegacyPayrollVB.Folha.Tests;

        public class FuncoesFolhaTests
        {
            [Fact]
            public void ArredondarValor_SemCasas_UsaDuas()
            {
                // Arrange
                var valor = 2.345m;

                // Act
                var result = FuncoesFolha.ArredondarValor(valor);

                // Assert
                Assert.Equal(2.35m, result);
            }

            [Fact]
            public void AcumularDesconto_SemLimite_SomaNoTotal()
            {
                // Arrange
                var total = 100m;

                // Act
                FuncoesFolha.AcumularDesconto(ref total, 50m);

                // Assert
                Assert.Equal(150m, total);
            }

            [Fact]
            public void AcumularDesconto_AcimaDoLimite_ParaNoLimite()
            {
                // Arrange
                var total = 100m;

                // Act
                FuncoesFolha.AcumularDesconto(ref total, 50m, 120m);

                // Assert
                Assert.Equal(120m, total);
            }

            [Fact]
            public void MinutosParaHoras_CentoECinquenta_ArredondaParaOPar()
            {
                // Arrange
                var minutos = 150;

                // Act
                var result = FuncoesFolha.MinutosParaHoras(minutos);

                // Assert
                Assert.Equal(2, result);
            }

            [Fact]
            public void ContarDiasUteis_Treze_Retorna10()
            {
                // Arrange
                var dias = 13;

                // Act
                var result = FuncoesFolha.ContarDiasUteis(dias);

                // Assert
                Assert.Equal(10, result);
            }

            [Fact]
            public void SomarAcimaDe_SomaSoOsMaiores()
            {
                // Arrange
                var valores = new[] { 1m, 5m, 10m };

                // Act
                var result = FuncoesFolha.SomarAcimaDe(valores, 4m);

                // Assert
                Assert.Equal(15m, result);
            }
        }
        ```
        """;

    private const string Cadastro = """
        ```csharp
        using System;
        using LegacyPayrollVB.Cadastro;
        using Xunit;

        namespace LegacyPayrollVB.Cadastro.Tests;

        public class CadastroDependentesTests
        {
            [Fact]
            public void Adicionar_UmDependente_FicaNoIndice0()
            {
                // Arrange
                var cadastro = new CadastroDependentes();

                // Act
                cadastro.Adicionar("Ana", 10);

                // Assert
                Assert.Equal("Ana", cadastro[0]);
                Assert.Equal(10, cadastro.get_Idade(0));
            }

            [Fact]
            public void Adicionar_DepoisSetIdade_TrocaAIdade()
            {
                // Arrange
                var cadastro = new CadastroDependentes();
                cadastro.Adicionar("Ana", 10);
                cadastro.set_Idade(0, 12);

                // Act
                var result = cadastro.ContarMenoresDe(12);

                // Assert
                Assert.Equal(0, result);
            }

            [Fact]
            public void TamanhoDoDocumento_Texto_RetornaOTamanho()
            {
                // Arrange
                var cadastro = new CadastroDependentes();

                // Act
                var result = cadastro.TamanhoDoDocumento("123.456");

                // Assert
                Assert.Equal(7, result);
            }

            [Fact]
            public void TamanhoDoDocumento_Numero_LancaMissingMember()
            {
                // Arrange
                var cadastro = new CadastroDependentes();

                // Act
                var exception = Record.Exception(() => cadastro.TamanhoDoDocumento(5));

                // Assert
                Assert.IsType<MissingMemberException>(exception);
            }
        }
        ```
        """;

    [Fact]
    public async Task Module_IsCalledAsAStaticClass_CoverageCountsItsLambda_AndMutationIsSkipped()
    {
        using var output = new TempDirectory();
        using var model = new ScriptedChatClient(Funcoes);

        var result = await new GenerationPipeline(model).RunAsync(
            new GenerateRequest(Repository.LegacyPayrollVB, "LegacyPayrollVB.Folha.FuncoesFolha", output.Path, new LlmSettings(), BatchSize: 10, Mutation: true),
            TestContext.Current.CancellationToken);

        Assert.Equal(6, result.AcceptedTests);
        Assert.Contains("## Visual Basic code under test", model.Requests[0][0].Text, StringComparison.Ordinal);

        Assert.True(result.Coverage is not null, $"Coverage missing: {result.CoverageProblem}");
        // The lambda's line is counted in the method it is written in, under the method's own name.
        var somar = Assert.Single(result.Coverage.Methods, m => m.Method.StartsWith("SomarAcimaDe(", StringComparison.Ordinal));
        Assert.Equal((3, 3), (somar.CoveredLines, somar.TotalLines));
        Assert.DoesNotContain(result.Coverage.Methods, m => m.Method.Contains('$', StringComparison.Ordinal));
        Assert.Equal(result.Coverage.TotalLines, result.Coverage.CoveredLines);

        Assert.Null(result.Mutation);
        Assert.Equal(MutationRunner.VisualBasicSkipped, result.MutationProblem);
    }

    [Fact]
    public async Task DefaultAndParameterizedProperties_AreCalledTheWayTheCSharpViewShows()
    {
        using var output = new TempDirectory();
        using var model = new ScriptedChatClient(Cadastro);

        var result = await new GenerationPipeline(model).RunAsync(
            new GenerateRequest(Repository.LegacyPayrollVB, "LegacyPayrollVB.Cadastro.CadastroDependentes", output.Path, new LlmSettings(), BatchSize: 10, Coverage: false),
            TestContext.Current.CancellationToken);

        Assert.All(result.Batches, batch => Assert.Null(batch.Problem));
        Assert.Equal(4, result.AcceptedTests);
        Assert.Contains("public int get_Idade(int indice);", model.Requests[0][1].Text, StringComparison.Ordinal);
        var warning = Assert.Single(result.Analysis.Methods.SelectMany(m => m.Warnings));
        Assert.Equal("documento.Length", warning.Code);
    }
}
