namespace Amber.Analysis.Tests;

/// <summary>
/// Late-bound calls (Visual Basic under <c>Option Strict Off</c>, C# <c>dynamic</c>) are resolved at run time,
/// so the classification can't see what they call: they are warnings, and the method stays testable.
/// </summary>
public class LateBindingTests
{
    [Fact]
    public void VisualBasicMemberOnObject_IsAWarning_AndTheMethodStaysTestable()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Cadastro", """
            Public Class Cadastro
                Public Function Tamanho(valor As Object) As Integer
                    Return valor.Length
                End Function
            End Class
            """);

        var method = analysis.Method("Tamanho");
        Assert.Equal(MethodCategory.Testable, method.Category);
        Assert.Empty(method.Findings);
        var warning = Assert.Single(method.Warnings);
        Assert.Equal("late-binding", warning.Kind);
        Assert.Equal("valor.Length", warning.Code);
        Assert.Equal(new SourceLocation("File0.vb", 3), warning.Location);
        Assert.Empty(warning.Via);
    }

    [Fact]
    public void VisualBasicLateBoundCallAndIndexer_AreWarnings()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Cadastro", """
            Public Class Cadastro
                Public Function Descrever(valor As Object) As String
                    Return valor.Descrever(1) & valor(0)
                End Function
            End Class
            """);

        var method = analysis.Method("Descrever");
        Assert.Equal(MethodCategory.Testable, method.Category);
        Assert.Equal(["valor.Descrever", "valor(0)"], method.Warnings.Select(w => w.Code));
    }

    [Fact]
    public void LateBoundCallThroughAHelper_ReportsTheCallChain()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Cadastro", """
            Public Class Cadastro
                Public Function Contar(valor As Object) As Integer
                    Return Medir(valor) + 1
                End Function

                Private Function Medir(valor As Object) As Integer
                    Return valor.Count
                End Function
            End Class
            """);

        var warning = Assert.Single(analysis.Method("Contar").Warnings);
        Assert.Equal("valor.Count", warning.Code);
        Assert.Equal(["Medir"], warning.Via);
    }

    [Fact]
    public void StrictVisualBasic_HasNoWarnings()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Cadastro", """
            Option Strict On

            Public Class Cadastro
                Public Function Tamanho(valor As String) As Integer
                    Return valor.Length
                End Function
            End Class
            """);

        Assert.Empty(analysis.Method("Tamanho").Warnings);
    }

    [Fact]
    public void CSharpDynamic_IsAWarning_AndTheMethodStaysTestable()
    {
        var analysis = TestCompilation.Analyze("App.Bag", """
            namespace App;
            public class Bag
            {
                public int Size(dynamic items) => items.Count;
            }
            """);

        var method = analysis.Method("Size");
        Assert.Equal(MethodCategory.Testable, method.Category);
        var warning = Assert.Single(method.Warnings);
        Assert.Equal("items.Count", warning.Code);
        Assert.Equal(new SourceLocation("File0.cs", 4), warning.Location);
    }

    [Fact]
    public void LateBoundCallOnAKnownType_StillMatchesTheRules()
    {
        // The overload is chosen at run time, but every File member touches the file system.
        var analysis = TestCompilation.Analyze("App.Saver", """
            namespace App;
            public class Saver
            {
                public void Save(dynamic text) => System.IO.File.WriteAllText("out.txt", text);
            }
            """);

        var method = analysis.Method("Save");
        Assert.Equal("filesystem", Assert.Single(method.Findings).RuleId);
        Assert.Empty(method.Warnings);
    }

    [Fact]
    public void LateBoundConstructorCall_InACleanConstructor_WarnsInstanceMethods()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Conversor", """
            Public Class Conversor
                Private ReadOnly tamanho As Integer

                Public Sub New(valor As Object)
                    tamanho = valor.Length
                End Sub

                Public Function Dobro() As Integer
                    Return tamanho * 2
                End Function

                Public Shared Function Triplo(x As Integer) As Integer
                    Return x * 3
                End Function
            End Class
            """);

        Assert.Equal(MethodCategory.Testable, analysis.Method("Dobro").Category);
        var warning = Assert.Single(analysis.Method("Dobro").Warnings);
        Assert.Equal(["constructor"], warning.Via);
        Assert.Empty(analysis.Method("Triplo").Warnings);
    }
}
