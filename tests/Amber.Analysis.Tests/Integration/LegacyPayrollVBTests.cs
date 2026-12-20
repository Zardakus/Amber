using Amber.Analysis.Loading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;

namespace Amber.Analysis.Tests.Integration;

/// <summary>
/// The Visual Basic sample's case catalog (samples/LegacyPayrollVB/README.md), checked end to end through MSBuildWorkspace.
/// </summary>
[Trait("Category", "Integration")]
public class LegacyPayrollVBTests(LegacyPayrollVBFixture fixture) : IClassFixture<LegacyPayrollVBFixture>
{
    [Theory]
    [InlineData("LegacyPayrollVB.Calculos.CalculadoraInss", "CalcularContribuicao", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Calculos.CalculadoraInss", "CalcularAliquotaEfetiva", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Calculos.CalculadoraInss", "CalcularContribuicaoInteira", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Calculos.CalculadoraIrrf", "CalcularImposto", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Calculos.CalculadoraIrrf", "DescreverFaixa", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Calculos.CalculadoraIrrf", "DividirEmParcelas", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Ferias.ServicoFerias", "CalcularDiasDeDireito", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Ferias.ServicoFerias", "CalcularValorFerias", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Ponto.ControlePonto", "RegistrarEntrada", MethodCategory.NotTestable)]
    [InlineData("LegacyPayrollVB.Ponto.ControlePonto", "EstaAtrasado", MethodCategory.NotTestable)]
    [InlineData("LegacyPayrollVB.Ponto.ControlePonto", "EhDiaUtil", MethodCategory.NotTestable)]
    [InlineData("LegacyPayrollVB.Ponto.ControlePonto", "CalcularHorasExtras", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Exportacao.ExportadorFolha", "MontarLinhaCsv", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Exportacao.ExportadorFolha", "ExportarCsv", MethodCategory.NotTestable)]
    [InlineData("LegacyPayrollVB.Exportacao.ExportadorFolha", "ContarRegistrosExportados", MethodCategory.NotTestable)]
    [InlineData("LegacyPayrollVB.Validacao.ValidadorCpf", "RemoverMascara", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Validacao.ValidadorCpf", "EhValido", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Validacao.ValidadorCpf", "Formatar", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Cadastro.GeradorMatricula", "GerarMatricula", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Cadastro.GeradorMatricula", "GerarSenhaProvisoria", MethodCategory.NotTestable)]
    [InlineData("LegacyPayrollVB.Cadastro.GeradorMatricula", "GerarProtocolo", MethodCategory.NotTestable)]
    [InlineData("LegacyPayrollVB.Folha.FuncoesFolha", "ArredondarValor", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Folha.FuncoesFolha", "AcumularDesconto", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Folha.FuncoesFolha", "MinutosParaHoras", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Folha.FuncoesFolha", "ContarDiasUteis", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Folha.FuncoesFolha", "SomarAcimaDe", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Cadastro.CadastroDependentes", "Adicionar", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Cadastro.CadastroDependentes", "Quantidade", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Cadastro.CadastroDependentes", "ContarMenoresDe", MethodCategory.Testable)]
    [InlineData("LegacyPayrollVB.Cadastro.CadastroDependentes", "TamanhoDoDocumento", MethodCategory.Testable)]
    public void Catalog_MethodsAreClassifiedAsDocumented(string className, string methodName, MethodCategory expected)
    {
        var method = fixture.Analyze(className).Method(methodName);

        Assert.Equal(expected, method.Category);
    }

    [Theory]
    [InlineData("LegacyPayrollVB.Calculos.CalculadoraInss", 3)]
    [InlineData("LegacyPayrollVB.Calculos.CalculadoraIrrf", 3)]
    [InlineData("LegacyPayrollVB.Ferias.ServicoFerias", 2)]
    [InlineData("LegacyPayrollVB.Ponto.ControlePonto", 4)]
    [InlineData("LegacyPayrollVB.Exportacao.ExportadorFolha", 3)]
    [InlineData("LegacyPayrollVB.Validacao.ValidadorCpf", 3)]
    [InlineData("LegacyPayrollVB.Cadastro.GeradorMatricula", 3)]
    [InlineData("LegacyPayrollVB.Folha.FuncoesFolha", 5)]
    [InlineData("LegacyPayrollVB.Cadastro.CadastroDependentes", 4)]
    public void EveryClass_IsAnalyzedWithAllItsPublicMethods(string className, int methods)
    {
        var analysis = fixture.Analyze(className);

        Assert.Equal(className, analysis.ClassName);
        Assert.Equal(LanguageNames.VisualBasic, analysis.Language);
        Assert.Equal(methods, analysis.Methods.Count);
    }

    [Fact]
    public void ProjectIsLoadedAsVisualBasicWithItsTargetFramework()
    {
        Assert.Equal("net10.0", fixture.Project.TargetFramework);
        Assert.Equal(LanguageNames.VisualBasic, fixture.Project.Language);
    }

    [Fact]
    public void TransitiveClockRead_PointsToTheHelperLineInTheVbFile()
    {
        var finding = Assert.Single(fixture.Analyze("LegacyPayrollVB.Ponto.ControlePonto").Method("EhDiaUtil").Findings);

        Assert.Equal("DateAndTime.Today", finding.Symbol);
        Assert.Equal(["ObterHoje"], finding.Via);
        Assert.Equal("Ponto/ControlePonto.vb", finding.Location?.FilePath);
    }

    [Fact]
    public void ExportarCsv_IsFlaggedForTheVisualBasicFileFunctions()
    {
        var findings = fixture.Analyze("LegacyPayrollVB.Exportacao.ExportadorFolha").Method("ExportarCsv").Findings;

        Assert.All(findings, f => Assert.Equal("filesystem", f.RuleId));
        Assert.Contains("FileSystem.FileOpen", findings.Select(f => f.Symbol));
    }

    [Fact]
    public void ServicoFerias_HasAMockableRepositoryAndTheTypesNeededToConfigureIt()
    {
        var analysis = fixture.Analyze("LegacyPayrollVB.Ferias.ServicoFerias");

        var dependency = Assert.Single(analysis.ConstructorDependencies);
        Assert.Equal("IRepositorioFuncionario", dependency.TypeName);
        Assert.True(dependency.IsMockable);
        Assert.Equal(
            ["LegacyPayrollVB.Dominio.Funcionario", "LegacyPayrollVB.Dominio.IRepositorioFuncionario", "LegacyPayrollVB.Dominio.PeriodoAquisitivo", "LegacyPayrollVB.Dominio.TipoContrato"],
            analysis.Context!.ReferencedTypes.Select(t => t.FullName));
    }

    [Fact]
    public void FuncoesFolha_IsAModule_AnalyzedLikeAStaticClass()
    {
        var analysis = fixture.Analyze("LegacyPayrollVB.Folha.FuncoesFolha");

        Assert.True(analysis.IsStaticClass);
        Assert.Empty(analysis.ConstructorDependencies);
        Assert.All(analysis.Methods, m => Assert.True(m.IsStatic));
    }

    [Fact]
    public void TamanhoDoDocumento_IsTestable_WithALateBindingWarning()
    {
        var method = fixture.Analyze("LegacyPayrollVB.Cadastro.CadastroDependentes").Method("TamanhoDoDocumento");

        Assert.Empty(method.Findings);
        var warning = Assert.Single(method.Warnings);
        Assert.Equal("late-binding", warning.Kind);
        Assert.Equal("documento.Length", warning.Code);
        Assert.Equal("Cadastro/CadastroDependentes.vb", warning.Location?.FilePath);
    }

    [Fact]
    public void OnlyTheLateBoundMethod_HasWarnings()
    {
        var classes = new[]
        {
            "Calculos.CalculadoraInss", "Calculos.CalculadoraIrrf", "Ferias.ServicoFerias", "Ponto.ControlePonto",
            "Exportacao.ExportadorFolha", "Validacao.ValidadorCpf", "Cadastro.GeradorMatricula", "Folha.FuncoesFolha",
            "Cadastro.CadastroDependentes",
        };

        var warned = classes
            .SelectMany(c => fixture.Analyze($"LegacyPayrollVB.{c}").Methods)
            .Where(m => m.Warnings.Count > 0)
            .Select(m => m.Name);

        Assert.Equal(["TamanhoDoDocumento"], warned);
    }

    [Fact]
    public void Signatures_AreVisualBasic()
    {
        var method = fixture.Analyze("LegacyPayrollVB.Folha.FuncoesFolha").Method("AcumularDesconto");

        Assert.StartsWith("Public Sub AcumularDesconto(ByRef total As Decimal", method.Signature, StringComparison.Ordinal);
    }

    [Fact]
    public void ClassNameWithoutTheRootNamespace_SuggestsTheFullName()
    {
        var exception = Assert.Throws<AmberAnalysisException>(() => fixture.Analyze("Calculos.CalculadoraInss"));

        Assert.Contains("Did you mean: LegacyPayrollVB.Calculos.CalculadoraInss?", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Compilation_HasTheSdkDefines_OnEveryOperatingSystem()
    {
        // Outside Windows, MSBuildWorkspace loses them (dotnet/roslyn#72014) and the loader puts them back.
        var options = (VisualBasicCompilationOptions)fixture.Project.Compilation.Options;
        var symbols = options.ParseOptions!.PreprocessorSymbols.ToDictionary(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase);

        Assert.Equal("Empty", symbols["_MyType"]);
        Assert.True(symbols.ContainsKey("NET10_0"));
    }

    [Fact]
    public async Task Defines_AreReadFromMSBuild_WithoutWritingToTheProject()
    {
        var defines = await ProjectInspector.ReadVisualBasicDefinesAsync(
            LegacyPayrollVBFixture.ProjectPath, targetFramework: null, TestContext.Current.CancellationToken);

        Assert.NotNull(defines);
        Assert.Contains("_MyType=\"Empty\"", defines, StringComparison.Ordinal);
        Assert.Contains("NET10_0=-1", defines, StringComparison.Ordinal);
    }
}
