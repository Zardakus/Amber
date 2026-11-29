using Amber.Analysis.Loading;

namespace Amber.Analysis.Tests.Loading;

public class ProjectInspectorTests
{
    [Fact]
    public void Parse_SingleTargetFramework()
    {
        var properties = ProjectInspector.Parse("""
            { "Properties": { "UsingMicrosoftNETSdk": "true", "TargetFramework": "net10.0", "TargetFrameworks": "" } }
            """);

        Assert.True(properties.IsSdkStyle);
        Assert.Equal(["net10.0"], properties.TargetFrameworks);
    }

    [Fact]
    public void Parse_MultiTargetedProject()
    {
        var properties = ProjectInspector.Parse("""
            { "Properties": { "UsingMicrosoftNETSdk": "true", "TargetFramework": "", "TargetFrameworks": "net48; net8.0;net10.0" } }
            """);

        Assert.Equal(["net48", "net8.0", "net10.0"], properties.TargetFrameworks);
    }

    [Fact]
    public void Parse_LegacyProjectIsNotSdkStyle()
    {
        var properties = ProjectInspector.Parse("""
            { "Properties": { "UsingMicrosoftNETSdk": "", "TargetFramework": "", "TargetFrameworks": "" } }
            """);

        Assert.False(properties.IsSdkStyle);
        Assert.Empty(properties.TargetFrameworks);
    }
}
