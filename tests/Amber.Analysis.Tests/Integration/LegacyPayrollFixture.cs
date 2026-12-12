namespace Amber.Analysis.Tests.Integration;

/// <summary>Opens samples/LegacyPayroll with MSBuildWorkspace once for all integration tests.</summary>
public sealed class LegacyPayrollFixture() : SampleProjectFixture(ProjectPath)
{
    public static string ProjectPath { get; } = SamplePath("LegacyPayroll", "LegacyPayroll.csproj");
}
