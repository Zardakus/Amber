namespace Amber.Analysis.Tests.Integration;

/// <summary>Opens samples/LegacyPayrollVB, the Visual Basic sample, with MSBuildWorkspace once for all its integration tests.</summary>
public sealed class LegacyPayrollVBFixture() : SampleProjectFixture(ProjectPath)
{
    public static string ProjectPath { get; } = SamplePath("LegacyPayrollVB", "LegacyPayrollVB.vbproj");
}
