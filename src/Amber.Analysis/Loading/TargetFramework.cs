using System.Globalization;
using System.Text.RegularExpressions;

namespace Amber.Analysis.Loading;

/// <summary>A target framework moniker such as <c>net8.0</c> or <c>net10.0-windows</c>.</summary>
internal sealed partial record TargetFramework(string Moniker, Version? Version)
{
    /// <summary>The oldest .NET version Amber supports (SDK-style projects on .NET 8 or later).</summary>
    public static readonly Version Minimum = new(8, 0);

    /// <summary>True for modern .NET 8+ monikers; false for .NET Framework, .NET Standard and older .NET Core.</summary>
    public bool IsSupported => Version is not null && Version >= Minimum;

    public static TargetFramework Parse(string moniker)
    {
        var match = ModernDotNet().Match(moniker.Trim());
        if (!match.Success)
        {
            return new TargetFramework(moniker.Trim(), null);
        }

        var version = new Version(
            int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["minor"].Value, CultureInfo.InvariantCulture));

        // net5.0+ only: "net48" has no dot and never matches; netcoreapp/netstandard don't match "net<digits>.".
        return new TargetFramework(moniker.Trim(), version);
    }

    /// <summary>The highest supported framework among <paramref name="monikers"/>, or null if none is supported.</summary>
    public static TargetFramework? SelectHighestSupported(IEnumerable<string> monikers) =>
        monikers
            .Select(Parse)
            .Where(f => f.IsSupported)
            .OrderByDescending(f => f.Version)
            .ThenBy(f => f.Moniker.Length) // prefer "net10.0" over "net10.0-windows"
            .FirstOrDefault();

    [GeneratedRegex(@"^net(?<major>\d+)\.(?<minor>\d+)(-[A-Za-z0-9.]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex ModernDotNet();
}
