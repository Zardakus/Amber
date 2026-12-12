using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;

namespace Amber.Analysis.Loading;

/// <summary>
/// Works around dotnet/roslyn#72014. Outside Windows, MSBuild turns the backslashes that escape the quotes of the
/// Visual Basic define switch into slashes, and MSBuildWorkspace drops every conditional compilation constant.
/// Without <c>_MyType</c> the compiler's My template becomes a Windows application that needs types .NET doesn't
/// have, so the project no longer compiles. The constants MSBuild computes are put back.
/// </summary>
internal static class VisualBasicDefines
{
    private const string MyType = "_MyType";

    /// <summary>A Visual Basic project without <c>_MyType</c>: the .NET SDK always defines it, so the defines were lost.</summary>
    public static bool AreMissing(Project project) =>
        project.ParseOptions is VisualBasicParseOptions options
        && !options.PreprocessorSymbols.Any(s => string.Equals(s.Key, MyType, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Adds the constants of <paramref name="finalDefineConstants"/> (MSBuild's <c>FinalDefineConstants</c>, such as
    /// <c>CONFIG="Debug",DEBUG=-1,_MyType="Empty"</c>) to the project, keeping the ones it already has.
    /// </summary>
    public static Solution Restore(Solution solution, ProjectId projectId, string finalDefineConstants)
    {
        var project = solution.GetProject(projectId)
            ?? throw new ArgumentException("The project is not in the solution.", nameof(projectId));
        if (project.ParseOptions is not VisualBasicParseOptions options)
        {
            return solution;
        }

        // The parser also predefines TARGET and VBC_VER with its own defaults: the project's values win.
        var restored = VisualBasicCommandLineParser.Default
            .Parse(["/define:" + finalDefineConstants], Path.GetDirectoryName(project.FilePath), sdkDirectory: null)
            .ParseOptions.PreprocessorSymbols;
        var names = options.PreprocessorSymbols.Select(s => s.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var parseOptions = options.WithPreprocessorSymbols(
            options.PreprocessorSymbols.Concat(restored.Where(s => !names.Contains(s.Key))));

        // The My template is parsed with the compilation options' parse options, not the documents' ones.
        solution = solution.WithProjectParseOptions(projectId, parseOptions);
        return project.CompilationOptions is VisualBasicCompilationOptions compilationOptions
            ? solution.WithProjectCompilationOptions(projectId, compilationOptions.WithParseOptions(parseOptions))
            : solution;
    }
}
