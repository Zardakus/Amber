namespace Amber.Analysis.Tests.Integration;

/// <summary>
/// The sample's case catalog (samples/LegacyPayroll/README.md), checked end to end through MSBuildWorkspace.
/// </summary>
[Trait("Category", "Integration")]
public class LegacyPayrollTests(LegacyPayrollFixture fixture) : IClassFixture<LegacyPayrollFixture>
{
    [Theory]
    [InlineData("LegacyPayroll.Calculos.CalculadoraInss", "CalcularContribuicao", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Calculos.CalculadoraInss", "CalcularAliquotaEfetiva", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Calculos.CalculadoraIrrf", "CalcularImposto", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Calculos.CalculadoraIrrf", "DescreverFaixa", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Ferias.ServicoFerias", "CalcularDiasDeDireito", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Ferias.ServicoFerias", "CalcularValorFerias", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Ponto.ControlePonto", "RegistrarEntrada", MethodCategory.NotTestable)]
    [InlineData("LegacyPayroll.Ponto.ControlePonto", "EstaAtrasado", MethodCategory.NotTestable)]
    [InlineData("LegacyPayroll.Ponto.ControlePonto", "EhDiaUtil", MethodCategory.NotTestable)]
    [InlineData("LegacyPayroll.Ponto.ControlePonto", "CalcularHorasExtras", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Exportacao.ExportadorFolha", "MontarLinhaCsv", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Exportacao.ExportadorFolha", "ExportarCsv", MethodCategory.NotTestable)]
    [InlineData("LegacyPayroll.Exportacao.ExportadorFolha", "ContarRegistrosExportados", MethodCategory.NotTestable)]
    [InlineData("LegacyPayroll.Validacao.ValidadorCpf", "RemoverMascara", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Validacao.ValidadorCpf", "EhValido", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Validacao.ValidadorCpf", "Formatar", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Cadastro.GeradorMatricula", "GerarMatricula", MethodCategory.Testable)]
    [InlineData("LegacyPayroll.Cadastro.GeradorMatricula", "GerarSenhaProvisoria", MethodCategory.NotTestable)]
    [InlineData("LegacyPayroll.Cadastro.GeradorMatricula", "GerarProtocolo", MethodCategory.NotTestable)]
    public void Catalog_MethodsAreClassifiedAsDocumented(string className, string methodName, MethodCategory expected)
    {
        var method = fixture.Analyze(className).Method(methodName);

        Assert.Equal(expected, method.Category);
    }

    [Fact]
    public void ProjectIsLoadedWithItsTargetFramework()
    {
        Assert.Equal("net10.0", fixture.Project.TargetFramework);
    }

    [Fact]
    public void TransitiveClockRead_PointsToTheHelperLine()
    {
        var finding = Assert.Single(fixture.Analyze("LegacyPayroll.Ponto.ControlePonto").Method("EhDiaUtil").Findings);

        Assert.Equal("DateTime.Today", finding.Symbol);
        Assert.Equal(["ObterHoje"], finding.Via);
        Assert.Equal("Ponto/ControlePonto.cs", finding.Location?.FilePath);
    }

    [Fact]
    public void ServicoFerias_HasAMockableRepositoryAndTheTypesNeededToConfigureIt()
    {
        var analysis = fixture.Analyze("LegacyPayroll.Ferias.ServicoFerias");

        var dependency = Assert.Single(analysis.ConstructorDependencies);
        Assert.Equal("IRepositorioFuncionario", dependency.TypeName);
        Assert.True(dependency.IsMockable);
        Assert.Equal(
            ["LegacyPayroll.Dominio.Funcionario", "LegacyPayroll.Dominio.IRepositorioFuncionario", "LegacyPayroll.Dominio.PeriodoAquisitivo", "LegacyPayroll.Dominio.TipoContrato"],
            analysis.Context!.ReferencedTypes.Select(t => t.FullName));
    }

    [Fact]
    public async Task NonexistentProject_FailsWithAClearMessage()
    {
        var exception = await Assert.ThrowsAsync<AmberAnalysisException>(() =>
            Analysis.Loading.ProjectLoader.LoadAsync(Path.Combine(Path.GetTempPath(), "does-not-exist.csproj"), TestContext.Current.CancellationToken));

        Assert.Contains("Project file not found", exception.Message, StringComparison.Ordinal);
    }
}
