using System.Text.Json;

namespace Amber.Verification.Coverage;

public sealed record MethodCoverage(string Method, int CoveredLines, int TotalLines, int CoveredBranches, int TotalBranches);

/// <summary>Line and branch coverage of the target class by the delivered tests. Informational: it gates nothing.</summary>
public sealed record ClassCoverage(int CoveredLines, int TotalLines, int CoveredBranches, int TotalBranches, IReadOnlyList<MethodCoverage> Methods)
{
    public double? LineRate => TotalLines == 0 ? null : (double)CoveredLines / TotalLines;

    public double? BranchRate => TotalBranches == 0 ? null : (double)CoveredBranches / TotalBranches;

    /// <summary>
    /// Reads coverlet's JSON report (module, then file, then class, then method) and keeps the target class,
    /// including the compiler-generated classes nested in it (lambdas, iterators), which coverlet names <c>Outer/Inner</c>.
    /// </summary>
    public static ClassCoverage? FromCoverletJson(string json, string className)
    {
        using var document = JsonDocument.Parse(json);
        var methods = new Dictionary<string, (int Covered, int Total, int CoveredBranches, int TotalBranches)>(StringComparer.Ordinal);

        foreach (var module in document.RootElement.EnumerateObject())
        {
            foreach (var file in module.Value.EnumerateObject())
            {
                foreach (var type in file.Value.EnumerateObject())
                {
                    var name = type.Name.Replace('/', '.');
                    if (name != className && !name.StartsWith(className + ".<", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foreach (var method in type.Value.EnumerateObject())
                    {
                        var lines = method.Value.GetProperty("Lines").EnumerateObject().Select(l => l.Value.GetInt32()).ToList();
                        var branches = method.Value.GetProperty("Branches").EnumerateArray().Select(b => b.GetProperty("Hits").GetInt32()).ToList();
                        var key = DisplayName(method.Name);
                        var previous = methods.GetValueOrDefault(key);
                        methods[key] = (
                            previous.Covered + lines.Count(h => h > 0),
                            previous.Total + lines.Count,
                            previous.CoveredBranches + branches.Count(h => h > 0),
                            previous.TotalBranches + branches.Count);
                    }
                }
            }
        }

        if (methods.Count == 0)
        {
            return null;
        }

        // A lambda is keyed by its method's bare name (no signature): add it to that method when there is just one.
        foreach (var lambda in methods.Keys.Where(k => !k.Contains('(', StringComparison.Ordinal)).ToList())
        {
            var owners = methods.Keys.Where(k => k.StartsWith(lambda + "(", StringComparison.Ordinal)).ToList();
            if (owners.Count == 1)
            {
                var (covered, total, coveredBranches, totalBranches) = methods[lambda];
                var owner = methods[owners[0]];
                methods[owners[0]] = (owner.Covered + covered, owner.Total + total, owner.CoveredBranches + coveredBranches, owner.TotalBranches + totalBranches);
                methods.Remove(lambda);
            }
        }

        var list = methods
            .Select(m => new MethodCoverage(m.Key, m.Value.Covered, m.Value.Total, m.Value.CoveredBranches, m.Value.TotalBranches))
            .OrderBy(m => m.Method, StringComparer.Ordinal)
            .ToList();
        return new ClassCoverage(list.Sum(m => m.CoveredLines), list.Sum(m => m.TotalLines), list.Sum(m => m.CoveredBranches), list.Sum(m => m.TotalBranches), list);
    }

    /// <summary><c>System.Int32 Ns.Class::Method(System.String)</c> becomes <c>Method(System.String)</c>; lambdas fold into their method.</summary>
    internal static string DisplayName(string coverletMethod)
    {
        var name = coverletMethod[(coverletMethod.IndexOf("::", StringComparison.Ordinal) + 2)..];
        if (name.StartsWith('<') && name.IndexOf('>', StringComparison.Ordinal) is var end and > 1)
        {
            return name[1..end]; // <Method>b__0_0(...) is a lambda inside Method
        }

        return name;
    }
}
