using Amber.Analysis.Rules;

namespace Amber.Analysis.Tests.Context;

/// <summary>
/// The prompt context of a Visual Basic class: the class in Visual Basic, for the logic, and its API as C# sees it,
/// for the calls. The expected texts are snapshots of the whole rendering.
/// </summary>
public class VisualBasicContextTests
{
    private const string Cadastro = """
        Imports System.Text

        Namespace Cadastro

            ' Guarda os dependentes de um funcionario.
            Public Class CadastroDependentes

                Private nomes As New List(Of String)
                Private idades As New List(Of Integer)

                Public Sub New()
                End Sub

                Public Sub New(nome As String, idade As Integer)
                    Adicionar(nome, idade)
                End Sub

                Public Event Alterado As EventHandler
                Public Event Removido(nome As String)
                Public WithEvents Origem As Origem
                Public Shared Total As Integer
                Public Const Limite As Integer = 10

                Public Sub Adicionar(nome As String, idade As Integer)
                    nomes.Add(nome)
                    idades.Add(idade)
                End Sub

                Default Public ReadOnly Property Item(indice As Integer) As String
                    Get
                        Return nomes(indice)
                    End Get
                End Property

                ' Com parametro e sem Default: o C# so ve get_Idade e set_Idade.
                Public Property Idade(indice As Integer) As Integer
                    Get
                        Return idades(indice)
                    End Get
                    Set(value As Integer)
                        idades(indice) = value
                    End Set
                End Property

                Public Property Titular As String

                Public ReadOnly Property Quantidade As Integer
                    Get
                        Return nomes.Count
                    End Get
                End Property

                Public Function Buscar(nome As String, Optional desde As Date = #1/1/2020#, Optional parte As String = Nothing) As Integer
                    Return nomes.IndexOf(nome)
                End Function

                Public Shared Function Criar() As CadastroDependentes
                    Return New CadastroDependentes()
                End Function

                Private Function Interno() As Integer
                    Return 0
                End Function

            End Class

            Public Class Origem
            End Class

        End Namespace
        """;

    private const string Funcoes = """
        Option Compare Text

        Namespace Folha

            Public Module FuncoesFolha

                Public Sub AcumularDesconto(ByRef total As Decimal, desconto As Decimal, Optional limite As Decimal = 0)
                    total = total + desconto
                    If limite > 0 And total > limite Then
                        total = limite
                    End If
                End Sub

                Public Function MinutosParaHoras(minutos As Integer) As Integer
                    Return CInt(minutos / 60)
                End Function

            End Module

        End Namespace
        """;

    [Fact]
    public void ClassSource_IsTheVisualBasicClass_WithBodiesOnlyForTheBatch_InItsFullNamespace()
    {
        var context = TestCompilation.AnalyzeVisualBasic("App.Cadastro.CadastroDependentes", Cadastro, method: "Adicionar").Context!;

        Assert.Equal("Visual Basic", context.Language);
        Assert.Equal(
            """
            Option Strict Off
            Option Infer On
            Option Compare Binary

            Imports System.Text

            Namespace App.Cadastro

                ' Guarda os dependentes de um funcionario.
                Public Class CadastroDependentes

                    Private nomes As New List(Of String)
                    Private idades As New List(Of Integer)

                    Public Sub New()

                    Public Sub New(nome As String, idade As Integer)

                    Public Event Alterado As EventHandler
                    Public Event Removido(nome As String)
                    Public WithEvents Origem As Origem
                    Public Shared Total As Integer
                    Public Const Limite As Integer = 10

                    Public Sub Adicionar(nome As String, idade As Integer)
                        nomes.Add(nome)
                        idades.Add(idade)
                    End Sub

                    Default Public ReadOnly Property Item(indice As Integer) As String

                    ' Com parametro e sem Default: o C# so ve get_Idade e set_Idade.
                    Public Property Idade(indice As Integer) As Integer

                    Public Property Titular As String

                    Public ReadOnly Property Quantidade As Integer

                    Public Function Buscar(nome As String, Optional desde As Date = #1/1/2020#, Optional parte As String = Nothing) As Integer

                    Public Shared Function Criar() As CadastroDependentes

                    Private Function Interno() As Integer

                End Class

            End Namespace

            """,
            context.ClassSource);
    }

    [Fact]
    public void CSharpView_ShowsTheClassAsCSharpCallsIt()
    {
        var context = TestCompilation.AnalyzeVisualBasic("App.Cadastro.CadastroDependentes", Cadastro, method: "Adicionar").Context!;

        Assert.Equal(
            """
            namespace App.Cadastro;

            public class CadastroDependentes
            {
                public CadastroDependentes();
                public CadastroDependentes(string nome, int idade);
                public event EventHandler Alterado;
                public delegate void RemovidoEventHandler(string nome);
                public event CadastroDependentes.RemovidoEventHandler Removido;
                public Origem Origem { get; set; }
                public static int Total;
                public const int Limite = 10;
                public void Adicionar(string nome, int idade);
                public string this[int indice] { get; }
                public int get_Idade(int indice);
                public void set_Idade(int indice, int value);
                public string Titular { get; set; }
                public int Quantidade { get; }
                public int Buscar(string nome, DateTime desde, string parte = null); // optional: desde = new DateTime(2020, 1, 1)
                public static CadastroDependentes Criar();
            }

            """,
            context.CSharpView);
    }

    [Fact]
    public void Module_IsAStaticClass_WithRefAndOptionalParameters_AndItsFileOptions()
    {
        var context = TestCompilation.AnalyzeVisualBasic("App.Folha.FuncoesFolha", Funcoes).Context!;

        Assert.Equal(
            """
            namespace App.Folha;

            public static class FuncoesFolha
            {
                public static void AcumularDesconto(ref decimal total, decimal desconto, decimal limite = 0);
                public static int MinutosParaHoras(int minutos);
            }

            """,
            context.CSharpView);
        Assert.StartsWith("Option Strict Off\nOption Infer On\nOption Compare Text\n\nNamespace App.Folha\n\n    Public Module FuncoesFolha\n", context.ClassSource, StringComparison.Ordinal);
        Assert.Contains("        Public Function MinutosParaHoras(minutos As Integer) As Integer\n            Return CInt(minutos / 60)\n        End Function\n", context.ClassSource, StringComparison.Ordinal);
    }

    [Fact]
    public void ReferencedTypes_AreRenderedInCSharp()
    {
        var context = TestCompilation.AnalyzeVisualBasic("App.Ferias.ServicoFerias", """
            Namespace Ferias
                Public Interface IRepositorio
                    Function Listar(ativos As Boolean) As IList(Of Funcionario)
                    Property Apelido(id As Integer) As String
                End Interface

                Public Module Calendario
                    Public Function Hoje() As Integer
                        Return 1
                    End Function
                End Module

                Public Class Funcionario
                    Public Sub New(nome As String, admissao As Date)
                    End Sub
                    Public Property Salario As Decimal
                    Public Property Nascimento As Date?
                    Public Property Codigo(digito As Integer) As String
                        Get
                            Return ""
                        End Get
                        Set(value As String)
                        End Set
                    End Property
                End Class

                Public Class ServicoFerias
                    Private repositorio As IRepositorio
                    Public Sub New(repositorio As IRepositorio)
                        Me.repositorio = repositorio
                    End Sub
                    Public Function Contar(ativos As Boolean) As Integer
                        Return repositorio.Listar(ativos).Count
                    End Function
                End Class
            End Namespace
            """).Context!;

        var repository = Assert.Single(context.ReferencedTypes, t => t.FullName == "App.Ferias.IRepositorio");
        Assert.Equal(
            """
            // namespace App.Ferias
            public interface IRepositorio
            {
                IList<Funcionario> Listar(bool ativos);
                string get_Apelido(int id);
                void set_Apelido(int id, string Value);
            }

            """,
            repository.Source);

        var employee = Assert.Single(context.ReferencedTypes, t => t.FullName == "App.Ferias.Funcionario");
        Assert.Equal(
            """
            // namespace App.Ferias
            public class Funcionario
            {
                public Funcionario(string nome, DateTime admissao);
                public decimal Salario { get; set; }
                public DateTime? Nascimento { get; set; }
            }

            """,
            employee.Source);
    }

    [Fact]
    public void CSharpClass_HasNoSeparateCSharpView()
    {
        var context = TestCompilation.Analyze("App.Relatorio", "namespace App; public class Relatorio { public int Ler() => 0; }").Context!;

        Assert.Equal("C#", context.Language);
        Assert.Null(context.CSharpView);
    }

    [Fact]
    public void TestConstructorDependencies_UseCSharpTypeNames_WhileTheReportKeepsVisualBasic()
    {
        var compilation = TestCompilation.CreateVisualBasic("App", """
            Public Class Exportador
                Public Sub New(conexao As String, linhas As IList(Of Integer), limite As Integer)
                End Sub
                Public Function Contar() As Integer
                    Return 0
                End Function
            End Class
            """);
        var target = new ClassAnalyzer(DependencyRuleSet.LoadDefault())
            .AnalyzeClass(compilation, [compilation], "App.Exportador", null, projectDirectory: string.Empty);

        Assert.Equal(["String", "IList(Of Integer)", "Integer"], target.Result.ConstructorDependencies.Select(d => d.TypeName));
        Assert.Equal(["string", "IList<int>", "int"], target.TestConstructorDependencies.Select(d => d.TypeName));
        Assert.Equal(target.Result.ConstructorDependencies.Select(d => d.Kind), target.TestConstructorDependencies.Select(d => d.Kind));
    }
}
