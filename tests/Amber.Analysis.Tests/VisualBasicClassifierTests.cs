using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;

namespace Amber.Analysis.Tests;

/// <summary>The dependency classification of Visual Basic code: the same walker as C#, over the IOperation tree.</summary>
public class VisualBasicClassifierTests
{
    [Fact]
    public void NowFromTheVisualBasicRuntime_IsNotTestable_WithTheVbFileAndLine()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Relogio", """
            Public Class Relogio
                Public Function EhManha() As Boolean
                    Return Now.Hour < 12
                End Function
            End Class
            """);

        var method = analysis.Method("EhManha");
        Assert.Equal(MethodCategory.NotTestable, method.Category);
        var finding = Assert.Single(method.Findings);
        Assert.Equal("clock", finding.RuleId);
        Assert.Equal("DateAndTime.Now", finding.Symbol);
        Assert.Equal(new SourceLocation("File0.vb", 3), finding.Location);
        Assert.Empty(finding.Via);
    }

    [Fact]
    public void ClockReadThroughPrivateFunction_ReportsTheCallChain()
    {
        // The function's declaring syntax is only its header: the walk has to start from the block.
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Calendario", """
            Public Class Calendario
                Public Function EhFimDeSemana() As Boolean
                    Dim dia = Hoje().DayOfWeek
                    Return dia = DayOfWeek.Saturday OrElse dia = DayOfWeek.Sunday
                End Function

                Private Function Hoje() As Date
                    Return Normalizar(Today)
                End Function

                Private Shared Function Normalizar(valor As Date) As Date
                    Return valor.Date
                End Function
            End Class
            """);

        var finding = Assert.Single(analysis.Method("EhFimDeSemana").Findings);
        Assert.Equal("DateAndTime.Today", finding.Symbol);
        Assert.Equal(["Hoje"], finding.Via);
        Assert.Equal(new SourceLocation("File0.vb", 8), finding.Location);
    }

    [Fact]
    public void ClockReadThroughPropertyBlock_IsDetected()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Carimbo", """
            Public Class Carimbo
                Private ReadOnly Property Agora As Date
                    Get
                        Return DateTime.UtcNow
                    End Get
                End Property

                Public Function Criar() As String
                    Return Agora.ToString("O")
                End Function
            End Class
            """);

        // Visual Basic shows DateTime by its keyword.
        var finding = Assert.Single(analysis.Method("Criar").Findings);
        Assert.Equal("Date.UtcNow", finding.Symbol);
        Assert.Equal(["Agora"], finding.Via);
    }

    [Fact]
    public void DefaultProperty_IsFollowed()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Agenda", """
            Public Class Agenda
                Default Public ReadOnly Property Item(indice As Integer) As String
                    Get
                        Return Now.AddDays(indice).ToString()
                    End Get
                End Property

                Public Function Primeiro() As String
                    Return Me(0)
                End Function
            End Class
            """);

        var finding = Assert.Single(analysis.Method("Primeiro").Findings);
        Assert.Equal("DateAndTime.Now", finding.Symbol);
        Assert.Equal(["Item"], finding.Via);
    }

    [Fact]
    public void Module_IsAStaticClass_WithStaticMethods()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Folha.FuncoesFolha", """
            Namespace Folha
                Public Module FuncoesFolha
                    Public Function Arredondar(valor As Decimal, Optional casas As Integer = 2) As Decimal
                        Return Math.Round(valor, casas)
                    End Function

                    Public Sub Acumular(ByRef total As Decimal, valor As Decimal)
                        total += valor
                    End Sub
                End Module
            End Namespace
            """);

        Assert.True(analysis.IsStaticClass);
        Assert.Equal(LanguageNames.VisualBasic, analysis.Language);
        Assert.Empty(analysis.ConstructionFindings);
        Assert.All(analysis.Methods, m =>
        {
            Assert.True(m.IsStatic);
            Assert.Equal(MethodCategory.Testable, m.Category);
        });
    }

    [Fact]
    public void Signatures_AreVisualBasic()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Calculo", """
            Public Class Calculo
                Public Function Somar(a As Integer, b As Integer) As Integer
                    Return a + b
                End Function
            End Class
            """);

        Assert.Equal("Public Function Somar(a As Integer, b As Integer) As Integer", analysis.Method("Somar").Signature);
    }

    [Fact]
    public void FieldAsNew_IsAFieldInitializer_ForInstanceMethodsOnly()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Sorteio", """
            Public Class Sorteio
                Private gerador As New Random

                Public Function Sortear() As Integer
                    Return gerador.Next(1, 7)
                End Function

                Public Shared Function Dobro(x As Integer) As Integer
                    Return x * 2
                End Function
            End Class
            """);

        var finding = Assert.Single(analysis.Method("Sortear").Findings);
        Assert.Equal("randomness", finding.RuleId);
        Assert.Equal(["field initializer"], finding.Via);
        Assert.Equal(MethodCategory.Testable, analysis.Method("Dobro").Category);
    }

    [Fact]
    public void AutoPropertyInitializer_IsAFieldInitializer()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Sessao", """
            Public Class Sessao
                Public Property Inicio As Date = Now

                Public Function EhAntiga() As Boolean
                    Return False
                End Function
            End Class
            """);

        var finding = Assert.Single(analysis.Method("EhAntiga").Findings);
        Assert.Equal("DateAndTime.Now", finding.Symbol);
        Assert.Equal(["field initializer"], finding.Via);
    }

    [Fact]
    public void ConstructorChainedWithMyBaseNew_IsFollowed()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Derivada", """
            Public Class Base
                Protected criado As Date

                Public Sub New()
                    criado = Now
                End Sub
            End Class

            Public Class Derivada
                Inherits Base

                Public Sub New()
                    MyBase.New()
                End Sub

                Public Function Valor() As Integer
                    Return 1
                End Function
            End Class
            """);

        var finding = Assert.Single(analysis.Method("Valor").Findings);
        Assert.Equal("DateAndTime.Now", finding.Symbol);
        Assert.Equal(["constructor", "MyBase.New"], finding.Via);
    }

    [Fact]
    public void InterfaceDependency_IsMockable_AndNotFollowed()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Servico", """
            Public Interface IArquivo
                Function Ler(id As Integer) As String
            End Interface

            Public Class ArquivoEmDisco
                Implements IArquivo

                Public Function Ler(id As Integer) As String Implements IArquivo.Ler
                    Return IO.File.ReadAllText(id & ".txt")
                End Function
            End Class

            Public Class Servico
                Private ReadOnly arquivo As IArquivo

                Public Sub New(arquivo As IArquivo)
                    Me.arquivo = arquivo
                End Sub

                Public Function Descrever(id As Integer) As String
                    Return "item " & arquivo.Ler(id)
                End Function
            End Class
            """);

        Assert.Equal(MethodCategory.Testable, analysis.Method("Descrever").Category);
        var dependency = Assert.Single(analysis.ConstructorDependencies);
        Assert.Equal(DependencyKind.Interface, dependency.Kind);
        Assert.True(dependency.IsMockable);
    }

    [Fact]
    public void ModuleFunctionCalledFromAClass_IsFollowed()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Relatorio", """
            Public Module Ambiente
                Public Function Usuario() As String
                    Return Environ("USERNAME")
                End Function
            End Module

            Public Class Relatorio
                Public Function Cabecalho() As String
                    Return "Gerado por " & Usuario()
                End Function
            End Class
            """);

        var finding = Assert.Single(analysis.Method("Cabecalho").Findings);
        Assert.Equal("environment", finding.RuleId);
        Assert.Equal("Interaction.Environ", finding.Symbol);
        Assert.Equal(["Usuario"], finding.Via);
    }

    [Fact]
    public void MySettings_IsConfiguration_ThroughTheDesignerGeneratedClass()
    {
        // My.Settings is the Settings designer's MySettings, generated into the project's source: its properties
        // read ApplicationSettingsBase's default property. The type comes from a package on .NET 10, so it's declared here.
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Calculadora", """
            Namespace Global.System.Configuration
                Public MustInherit Class ApplicationSettingsBase
                    Default Public Property Item(propertyName As String) As Object
                        Get
                            Return Nothing
                        End Get
                        Set(value As Object)
                        End Set
                    End Property

                    Public Shared Function Synchronized(settings As ApplicationSettingsBase) As ApplicationSettingsBase
                        Return settings
                    End Function
                End Class
            End Namespace

            Namespace My
                Partial Friend NotInheritable Class MySettings
                    Inherits Global.System.Configuration.ApplicationSettingsBase

                    Private Shared defaultInstance As MySettings = CType(Global.System.Configuration.ApplicationSettingsBase.Synchronized(New MySettings()), MySettings)

                    Public Shared ReadOnly Property [Default]() As MySettings
                        Get
                            Return defaultInstance
                        End Get
                    End Property

                    Public ReadOnly Property Taxa() As Decimal
                        Get
                            Return CType(Me("Taxa"), Decimal)
                        End Get
                    End Property
                End Class

                <Global.Microsoft.VisualBasic.HideModuleName()>
                Friend Module MySettingsProperty
                    Friend ReadOnly Property Settings() As Global.App.My.MySettings
                        Get
                            Return Global.App.My.MySettings.Default
                        End Get
                    End Property
                End Module
            End Namespace

            Public Class Calculadora
                Public Function Desconto(valor As Decimal) As Decimal
                    Return valor * My.Settings.Taxa
                End Function
            End Class
            """);

        var method = analysis.Method("Desconto");
        Assert.Equal(MethodCategory.NotTestable, method.Category);
        var finding = Assert.Single(method.Findings);
        Assert.Equal("configuration", finding.RuleId);
        Assert.Equal("ApplicationSettingsBase.Item", finding.Symbol);
        Assert.Equal(["Taxa"], finding.Via);
    }

    [Fact]
    public void CSharpCallingIntoAVisualBasicProject_IsFollowedIntoTheVbSource()
    {
        // A C# project sees a referenced Visual Basic project as metadata, as MSBuildWorkspace builds it:
        // the walker finds the source again in the Visual Basic compilation.
        var library = TestCompilation.CreateVisualBasicLibrary("LegacyLib", "Legado", """
            Public Module Datas
                Public Function Hoje() As Date
                    Return Today
                End Function
            End Module
            """);
        using var image = new MemoryStream();
        Assert.True(library.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success);
        var compilation = TestCompilation.CreateWith([MetadataReference.CreateFromImage(image.ToArray())], """
            namespace App;
            public class Relatorio
            {
                public string Titulo() => "Relatorio de " + Legado.Datas.Hoje().ToString("d");
            }
            """);

        var analysis = new ClassAnalyzer(DependencyRuleSet.LoadDefault())
            .Analyze(compilation, [compilation, library], "App.Relatorio", methodName: null, projectDirectory: string.Empty);

        var finding = Assert.Single(analysis.Method("Titulo").Findings);
        Assert.Equal("DateAndTime.Today", finding.Symbol);
        Assert.Equal(["Hoje"], finding.Via);
        Assert.Equal(new SourceLocation("File0.vb", 3), finding.Location);
    }
}
