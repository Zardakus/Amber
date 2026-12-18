using Amber.Analysis;
using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.Extensions.AI;

namespace Amber.Generation.Tests;

/// <summary>The prompts for a Visual Basic class: its logic in Visual Basic, its calls in C#.</summary>
public class VisualBasicPromptTests
{
    private const string Source = """
        Namespace Cadastro
            Public Interface IRepositorio
                Function Nomes() As IList(Of String)
            End Interface

            Public Class CadastroDependentes
                Private repositorio As IRepositorio
                Public Sub New(repositorio As IRepositorio, prefixo As String)
                    Me.repositorio = repositorio
                End Sub

                Public Property Idade(indice As Integer) As Integer
                    Get
                        Return indice
                    End Get
                    Set(value As Integer)
                    End Set
                End Property

                Public Function Quantidade() As Integer
                    Return repositorio.Nomes().Count
                End Function
            End Class
        End Namespace

        Namespace Folha
            Public Module FuncoesFolha
                Public Function MinutosParaHoras(minutos As Integer) As Integer
                    Return CInt(minutos / 60)
                End Function
            End Module
        End Namespace
        """;

    [Fact]
    public void SystemPrompt_IsTheCSharpOne_PlusTheVisualBasicSection()
    {
        var csharp = PromptBuilder.Build(CSharpTarget(), CSharpTarget().BuildContext(["Total"]))[0].Text;
        var target = Analyze("App.Folha.FuncoesFolha");

        var system = PromptBuilder.Build(target, target.BuildContext(["MinutosParaHoras"]))[0].Text;

        Assert.StartsWith(csharp + "\n\n## Visual Basic code under test\n", system, StringComparison.Ordinal);
        Assert.Contains("`CInt(2.5)` is `2`", system, StringComparison.Ordinal);
        Assert.Contains("`\\` is integer division", system, StringComparison.Ordinal);
        Assert.Contains("`obj.get_Nome(i)` and `obj.set_Nome(i, value)`", system, StringComparison.Ordinal);
        Assert.Contains("`Dim a(3)` has four elements", system, StringComparison.Ordinal);
        Assert.DoesNotContain("Visual Basic", csharp, StringComparison.Ordinal);
    }

    [Fact]
    public void BatchPrompt_ShowsTheVisualBasicClass_ThenTheClassAsCSharpSeesIt()
    {
        var target = Analyze("App.Cadastro.CadastroDependentes");

        var messages = PromptBuilder.Build(target, target.BuildContext(["Quantidade"]));

        Assert.Equal([ChatRole.System, ChatRole.User], messages.Select(m => m.Role));
        var user = messages[1].Text;
        Assert.StartsWith("Write characterization tests for these methods of `App.Cadastro.CadastroDependentes`: `Quantidade`.", user, StringComparison.Ordinal);
        Assert.Contains("```vb\nOption Strict Off\n", user, StringComparison.Ordinal);
        Assert.Contains("Return repositorio.Nomes().Count", user, StringComparison.Ordinal);
        Assert.Contains("## The class as C# sees it", user, StringComparison.Ordinal);
        Assert.Contains("    public int get_Idade(int indice);\n    public void set_Idade(int indice, int value);", user, StringComparison.Ordinal);
        Assert.Contains("    IList<string> Nomes();", user, StringComparison.Ordinal);
        Assert.Contains("`namespace App.Cadastro.Tests;`, in `public class CadastroDependentesTests`", user, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", user, StringComparison.Ordinal);
    }

    [Fact]
    public void ConstructionNotes_NameTheDependenciesTypesInCSharp()
    {
        var target = Analyze("App.Cadastro.CadastroDependentes");

        var user = PromptBuilder.Build(target, target.BuildContext(["Quantidade"]))[1].Text;

        Assert.Contains("- `IRepositorio repositorio`: create it with `Substitute.For<IRepositorio>()`", user, StringComparison.Ordinal);
        Assert.Contains("- `string prefixo`: pass a literal value", user, StringComparison.Ordinal);
    }

    [Fact]
    public void ConstructionNotes_ForAModule_CallItsMembersOnTheModule()
    {
        var target = Analyze("App.Folha.FuncoesFolha");

        var user = PromptBuilder.Build(target, target.BuildContext(["MinutosParaHoras"]))[1].Text;

        Assert.Contains(
            "`FuncoesFolha` is a Visual Basic `Module`, a static class to C#: call its methods on it, as `FuncoesFolha.MinutosParaHoras(...)`.",
            user,
            StringComparison.Ordinal);
        Assert.Contains("public static class FuncoesFolha", user, StringComparison.Ordinal);
    }

    [Fact]
    public void FixPrompt_ForVisualBasic_RemindsHowCSharpCallsTheCode_AndTheCSharpOneDoesNotChange()
    {
        TestToFix[] tests = [new TestToFix("T", TestProblem.DoesNotCompile, "CS1545", "[Fact]\npublic void T() { }")];

        var csharp = FixPromptBuilder.Build(tests).Text;
        var visualBasic = FixPromptBuilder.Build(tests, "Visual Basic").Text;

        Assert.Equal(csharp, FixPromptBuilder.Build(tests, "C#").Text);
        Assert.DoesNotContain("Visual Basic", csharp, StringComparison.Ordinal);
        Assert.Contains("`get_Nome(i)` and `set_Nome(i, value)`", visualBasic, StringComparison.Ordinal);
        Assert.Equal(csharp, visualBasic.Replace(VisualBasicNote(visualBasic), string.Empty, StringComparison.Ordinal));
    }

    /// <summary>The paragraph the Visual Basic fix prompt adds, with the blank line after it.</summary>
    private static string VisualBasicNote(string text)
    {
        var start = text.IndexOf("The code under test is Visual Basic", StringComparison.Ordinal);
        var end = text.IndexOf("### `T`", start, StringComparison.Ordinal);
        return text[start..end];
    }

    private static AnalyzedClass Analyze(string className)
    {
        var compilation = VisualBasicCompilation.Create(
            "Test",
            [VisualBasicSyntaxTree.ParseText(Source, path: "Cadastro.vb")],
            References(),
            new VisualBasicCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                rootNamespace: "App",
                globalImports: GlobalImport.Parse("System", "System.Collections.Generic"),
                optionStrict: OptionStrict.Off));
        return new ClassAnalyzer(DependencyRuleSet.LoadDefault()).AnalyzeClass(compilation, [compilation], className, null, string.Empty);
    }

    private static AnalyzedClass CSharpTarget()
    {
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "Test",
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText("namespace App; public class Calc { public int Total(int a) => a; }")],
            References(),
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        return new ClassAnalyzer(DependencyRuleSet.LoadDefault()).AnalyzeClass(compilation, [compilation], "App.Calc", null, string.Empty);
    }

    private static IEnumerable<MetadataReference> References() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
}
