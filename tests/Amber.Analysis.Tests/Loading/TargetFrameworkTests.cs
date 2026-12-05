using Amber.Analysis.Loading;

namespace Amber.Analysis.Tests.Loading;

public class TargetFrameworkTests
{
    [Theory]
    [InlineData("net8.0", true)]
    [InlineData("net9.0", true)]
    [InlineData("net10.0", true)]
    [InlineData("net8.0-windows", true)]
    [InlineData("net10.0-windows10.0.19041.0", true)]
    [InlineData("net7.0", false)]
    [InlineData("net6.0", false)]
    [InlineData("net48", false)]
    [InlineData("net472", false)]
    [InlineData("netstandard2.0", false)]
    [InlineData("netcoreapp3.1", false)]
    [InlineData("", false)]
    public void IsSupported_OnlyForDotNet8OrLater(string moniker, bool expected)
    {
        Assert.Equal(expected, TargetFramework.Parse(moniker).IsSupported);
    }

    [Fact]
    public void SelectHighestSupported_PicksTheNewestModernFramework()
    {
        var selected = TargetFramework.SelectHighestSupported(["net48", "net8.0", "net10.0-windows", "net10.0", "netstandard2.0"]);

        Assert.Equal("net10.0", selected?.Moniker);
    }

    [Fact]
    public void SelectHighestSupported_ReturnsNullWhenNothingIsSupported()
    {
        Assert.Null(TargetFramework.SelectHighestSupported(["net48", "netstandard2.0"]));
    }
}
