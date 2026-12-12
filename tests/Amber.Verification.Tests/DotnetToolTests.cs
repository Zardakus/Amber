namespace Amber.Verification.Tests;

public sealed class DotnetToolTests : IDisposable
{
    private const string PackageId = "Coverlet.Console";
    private const string Version = "10.1.1";
    private const string Command = "coverlet";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"amber-tool-test-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void ShimWithoutItsStore_IsNotInstalled()
    {
        // What a temp cleanup left on 2026-12-12: the shim, and nothing it could start.
        WriteShim();
        Directory.CreateDirectory(Path.Combine(_directory, ".store"));

        Assert.False(DotnetTool.IsInstalled(_directory, PackageId, Version, Command));
    }

    [Fact]
    public void ShimWithItsStore_IsInstalled()
    {
        WriteShim();
        WriteStore("net8.0", "net10.0");

        Assert.True(DotnetTool.IsInstalled(_directory, PackageId, Version, Command));
    }

    [Fact]
    public void StoreWithoutAnEntryPoint_IsNotInstalled()
    {
        WriteShim();
        WriteStore("net8.0", "net10.0");
        File.Delete(Path.Combine(ToolsFolder("net10.0"), "coverlet.console.dll"));

        Assert.False(DotnetTool.IsInstalled(_directory, PackageId, Version, Command));
    }

    [Fact]
    public void StoreWithoutTheShim_IsNotInstalled()
    {
        WriteStore("net10.0");

        Assert.False(DotnetTool.IsInstalled(_directory, PackageId, Version, Command));
    }

    private void WriteShim()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, OperatingSystem.IsWindows() ? $"{Command}.exe" : Command), "shim");
    }

    // The layout dotnet tool install --tool-path leaves: the package id in lowercase, one folder per target framework.
    private void WriteStore(params string[] frameworks)
    {
        foreach (var framework in frameworks)
        {
            var folder = ToolsFolder(framework);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "DotnetToolSettings.xml"), $"""
                <?xml version="1.0" encoding="utf-8"?>
                <DotNetCliTool Version="1">
                  <Commands>
                    <Command Name="{Command}" EntryPoint="coverlet.console.dll" Runner="dotnet" />
                  </Commands>
                </DotNetCliTool>
                """);
            File.WriteAllText(Path.Combine(folder, "coverlet.console.dll"), "tool");
        }
    }

    private string ToolsFolder(string framework) =>
        Path.Combine(_directory, ".store", "coverlet.console", Version, "coverlet.console", Version, "tools", framework, "any");
}
