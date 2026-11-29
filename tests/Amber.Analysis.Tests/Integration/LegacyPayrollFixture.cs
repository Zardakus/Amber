using Amber.Analysis.Loading;
using Amber.Analysis.Rules;

namespace Amber.Analysis.Tests.Integration;

/// <summary>Opens samples/LegacyPayroll with MSBuildWorkspace once for all integration tests.</summary>
public sealed class LegacyPayrollFixture : IAsyncLifetime
{
    private LoadedProject? _project;

    public static string ProjectPath { get; } =
        Path.Combine(RepositoryRoot(), "samples", "LegacyPayroll", "LegacyPayroll.csproj");

    public LoadedProject Project => _project ?? throw new InvalidOperationException("Fixture not initialized.");

    public async ValueTask InitializeAsync() =>
        _project = await ProjectLoader.LoadAsync(ProjectPath, TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public ClassAnalysis Analyze(string className) =>
        new ClassAnalyzer(DependencyRuleSet.LoadDefault()).Analyze(
            Project.Compilation,
            Project.RelatedCompilations,
            className,
            methodName: null,
            Path.GetDirectoryName(Project.ProjectPath)!,
            Project.ProjectPath,
            Project.TargetFramework);

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Amber.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not find the repository root (Amber.slnx).");
    }
}
