namespace Amber.Verification.Tests;

public class BuildOutputTests
{
    [Fact]
    public void ParseErrors_ReadsCompilerErrorsWithFileLineAndCode()
    {
        const string output = """
            C:\tmp\amber\x\Tests\Batch01.cs(12,27): error CS1061: 'CalculadoraInss' does not contain a definition for 'CalcularDesconto' [C:\tmp\amber\x\Amber.Sandbox.csproj]
            C:\tmp\amber\x\Tests\Batch01.cs(3,7): error CS0246: The type or namespace name 'FluentAssertions' could not be found [C:\tmp\amber\x\Amber.Sandbox.csproj]
            C:\tmp\amber\x\Tests\Batch01.cs(20,1): warning CS8618: Non-nullable property [C:\tmp\amber\x\Amber.Sandbox.csproj]
            """;

        var errors = BuildOutput.ParseErrors(output);

        Assert.Equal(2, errors.Count);
        Assert.Equal(new BuildDiagnostic(@"C:\tmp\amber\x\Tests\Batch01.cs", 12, 27, "CS1061", "'CalculadoraInss' does not contain a definition for 'CalcularDesconto'"), errors[0]);
        Assert.Equal("CS0246", errors[1].Code);
    }

    [Fact]
    public void ParseErrors_ReadsProjectLevelErrors()
    {
        const string output = "/home/u/.nuget/x.targets(10,5): error NU1101: Unable to find package Foo. [/tmp/a.csproj]\nMSBUILD : error MSB1009: Project file does not exist.";

        var errors = BuildOutput.ParseErrors(output);

        Assert.Equal(["NU1101", "MSB1009"], errors.Select(e => e.Code));
        Assert.Null(errors[1].File);
    }

    [Fact]
    public void ParseErrors_DeduplicatesRepeatedLines()
    {
        const string line = "/t/Batch01.cs(1,1): error CS1002: ; expected [/t/a.csproj]";

        Assert.Single(BuildOutput.ParseErrors(line + "\n" + line));
    }
}
