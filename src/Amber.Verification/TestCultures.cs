using System.Globalization;

namespace Amber.Verification;

/// <summary>The cultures tests run under: the machine's, and one that formats numbers differently.</summary>
public static class TestCultures
{
    /// <summary>
    /// A culture whose decimal separator differs from <paramref name="primary"/>'s, so a test that only passes
    /// because of how the current culture formats numbers (or dates) fails under it and is quarantined.
    /// </summary>
    public static CultureInfo AlternativeTo(CultureInfo primary) =>
        primary.NumberFormat.NumberDecimalSeparator == ","
            ? CultureInfo.InvariantCulture
            : CultureInfo.GetCultureInfo("pt-BR");

    public static string Describe(CultureInfo culture) => culture.Name.Length == 0 ? "invariant" : culture.Name;
}
