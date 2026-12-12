using Amber.Analysis.Loading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic;

namespace Amber.Analysis.Tests.Loading;

/// <summary>
/// The workaround for dotnet/roslyn#72014: outside Windows, MSBuildWorkspace loses the defines of a Visual Basic
/// project, and the My template no longer compiles.
/// </summary>
public class VisualBasicDefinesTests
{
    /// <summary>The define switch as MSBuildWorkspace gets it on Linux: MSBuild turned each <c>\"</c> into <c>/"</c>.</summary>
    private const string DefineSwitchOnLinux = "/define:\"CONFIG=/\"Debug/\",DEBUG=-1,TRACE=-1,_MyType=/\"Empty/\",NET=-1,NET10_0=-1\"";

    private const string FinalDefineConstants = """CONFIG="Debug",DEBUG=-1,TRACE=-1,_MyType="Empty",NET=-1,NET10_0=-1""";

    [Fact]
    public async Task ProjectLoadedOnLinux_DoesNotCompile_BecauseTheMyTemplateBecomesAWindowsApplication()
    {
        using var workspace = new AdhocWorkspace();
        var project = LoadedOnLinux(workspace);

        Assert.True(VisualBasicDefines.AreMissing(project));
        Assert.Contains(await ErrorsAsync(project), e => e.Id == "BC30002" && e.GetMessage().Contains("ApplicationBase", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Restore_PutsTheDefinesBack_AndTheProjectCompiles()
    {
        using var workspace = new AdhocWorkspace();
        var project = LoadedOnLinux(workspace);

        project = VisualBasicDefines.Restore(project.Solution, project.Id, FinalDefineConstants).GetProject(project.Id)!;

        Assert.False(VisualBasicDefines.AreMissing(project));
        Assert.Empty(await ErrorsAsync(project));
        var symbols = ((VisualBasicParseOptions)project.ParseOptions!).PreprocessorSymbols.ToDictionary(s => s.Key, s => s.Value);
        Assert.Equal("Empty", symbols["_MyType"]);
        Assert.Equal("Debug", symbols["CONFIG"]);
        Assert.True(symbols.ContainsKey("NET10_0"));
        Assert.Equal("library", symbols["TARGET"]);
    }

    [Fact]
    public void CSharpProject_IsLeftAlone()
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("App", LanguageNames.CSharp);

        Assert.False(VisualBasicDefines.AreMissing(project));
    }

    /// <summary>A Visual Basic library opened the way MSBuildWorkspace opens it on Linux, from the compiler's command line.</summary>
    private static Project LoadedOnLinux(AdhocWorkspace workspace)
    {
        var arguments = VisualBasicCommandLineParser.Default.Parse(
            ["/target:library", DefineSwitchOnLinux], Path.GetTempPath(), sdkDirectory: null);
        var info = ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            "Legado",
            "Legado",
            LanguageNames.VisualBasic,
            compilationOptions: arguments.CompilationOptions,
            parseOptions: arguments.ParseOptions,
            metadataReferences: TestCompilation.PlatformReferences);

        var project = workspace.AddProject(info);
        return workspace.AddDocument(project.Id, "Relogio.vb", SourceText.From("""
            Public Class Relogio
                Public Function Agora() As Date
                    Return Date.Now
                End Function
            End Class
            """)).Project;
    }

    private static async Task<IReadOnlyList<Diagnostic>> ErrorsAsync(Project project)
    {
        var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);
        return compilation!.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
    }
}
