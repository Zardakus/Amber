using System.Globalization;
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
    /// <remarks>
    /// A compiler-generated method (a lambda, an iterator's <c>MoveNext</c>) is counted in the method it was written in.
    /// coverlet 10 already reports a lambda's lines under that method, in both languages; this covers reports that list
    /// generated methods on their own. C# names a lambda after its method (<c>&lt;Total&gt;b__1_0</c>), which settles it
    /// when the name has no overloads. Visual Basic doesn't (<c>_Closure$__1-0</c>, <c>_Lambda$__0</c>), so the rest go
    /// by source lines: to the declared method whose lines enclose theirs. The compilers put a line of every method in
    /// the report at its start and its end (<c>{</c> and <c>}</c>, <c>Function</c> and <c>End Function</c>), so a
    /// method's lines enclose its lambdas'.
    /// </remarks>
    public static ClassCoverage? FromCoverletJson(string json, string className)
    {
        using var document = JsonDocument.Parse(json);
        var methods = new Dictionary<string, Counts>(StringComparer.Ordinal);
        var spans = new List<(string Method, string File, int First, int Last)>();
        var generated = new List<GeneratedMethod>();

        foreach (var module in document.RootElement.EnumerateObject())
        {
            foreach (var file in module.Value.EnumerateObject())
            {
                foreach (var type in file.Value.EnumerateObject())
                {
                    var name = type.Name.Replace('/', '.');
                    var nested = name.StartsWith(className + ".", StringComparison.Ordinal) ? name[(className.Length + 1)..] : null;
                    if (name != className && (nested is null || !IsCompilerGenerated(nested)))
                    {
                        continue;
                    }

                    foreach (var method in type.Value.EnumerateObject())
                    {
                        var lines = method.Value.GetProperty("Lines").EnumerateObject()
                            .Select(l => (Line: int.Parse(l.Name, CultureInfo.InvariantCulture), Hits: l.Value.GetInt32()))
                            .ToList();
                        var branches = method.Value.GetProperty("Branches").EnumerateArray().Select(b => b.GetProperty("Hits").GetInt32()).ToList();
                        var counts = new Counts(lines.Count(l => l.Hits > 0), lines.Count, branches.Count(h => h > 0), branches.Count);
                        var key = DisplayName(method.Name);

                        if (nested is not null || IsCompilerGenerated(MemberName(method.Name)))
                        {
                            generated.Add(new GeneratedMethod(key, Owner(nested, method.Name), file.Name, lines.Select(l => l.Line).ToList(), counts));
                            continue;
                        }

                        methods[key] = methods.GetValueOrDefault(key) + counts;
                        if (lines.Count > 0)
                        {
                            spans.Add((key, file.Name, lines.Min(l => l.Line), lines.Max(l => l.Line)));
                        }
                    }
                }
            }
        }

        foreach (var method in generated.Where(g => g.Lines.Count > 0))
        {
            var key = OwnerByName(method, methods.Keys) ?? OwnerByLines(method, spans) ?? method.Key;
            methods[key] = methods.GetValueOrDefault(key) + method.Counts;
        }

        if (methods.Count == 0)
        {
            return null;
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
        var name = MemberName(coverletMethod);
        if (name.StartsWith('<') && name.IndexOf('>', StringComparison.Ordinal) is var end and > 1)
        {
            return name[1..end]; // <Method>b__0_0(...) is a lambda inside Method
        }

        return name;
    }

    private static string MemberName(string coverletMethod) =>
        coverletMethod[(coverletMethod.IndexOf("::", StringComparison.Ordinal) + 2)..];

    /// <summary>
    /// Names only compilers give: C#'s <c>&lt;&gt;c</c>, <c>&lt;Total&gt;d__3</c> and <c>&lt;Total&gt;b__1_0</c>,
    /// Visual Basic's <c>_Closure$__1-0</c>, <c>_Lambda$__0</c> and <c>VB$StateMachine_3_Total</c>.
    /// </summary>
    private static bool IsCompilerGenerated(string name) =>
        name.StartsWith('<')
        || name.StartsWith("_Closure$__", StringComparison.Ordinal)
        || name.StartsWith("_Lambda$__", StringComparison.Ordinal)
        || name.StartsWith("VB$StateMachine_", StringComparison.Ordinal);

    /// <summary>The method a generated one belongs to, when its name or its class's name says so.</summary>
    private static string? Owner(string? nestedType, string coverletMethod)
    {
        var member = MemberName(coverletMethod);
        foreach (var name in new[] { member, nestedType })
        {
            if (name is null)
            {
                continue;
            }

            if (name.StartsWith('<') && name.IndexOf('>', StringComparison.Ordinal) is var end and > 1)
            {
                return name[1..end];
            }

            // VB$StateMachine_3_Total is the iterator or async state machine of Total.
            if (name.StartsWith("VB$StateMachine_", StringComparison.Ordinal) && name.IndexOf('_', "VB$StateMachine_".Length) is var underscore and > 0)
            {
                return name[(underscore + 1)..];
            }
        }

        return null;
    }

    private static string? OwnerByName(GeneratedMethod method, IEnumerable<string> declared)
    {
        if (method.Owner is not { } owner)
        {
            return null;
        }

        var candidates = declared.Where(k => k.StartsWith(owner + "(", StringComparison.Ordinal)).Take(2).ToList();
        return candidates.Count == 1 ? candidates[0] : null;
    }

    /// <summary>The innermost declared method, in the same file, whose lines enclose all of the generated method's lines.</summary>
    private static string? OwnerByLines(GeneratedMethod method, IReadOnlyList<(string Method, string File, int First, int Last)> spans)
    {
        var first = method.Lines.Min();
        var last = method.Lines.Max();
        return spans
            .Where(s => s.File == method.File && s.First <= first && last <= s.Last)
            .OrderBy(s => s.Last - s.First)
            .Select(s => s.Method)
            .FirstOrDefault();
    }

    private readonly record struct Counts(int Covered, int Total, int CoveredBranches, int TotalBranches)
    {
        public static Counts operator +(Counts a, Counts b) =>
            new(a.Covered + b.Covered, a.Total + b.Total, a.CoveredBranches + b.CoveredBranches, a.TotalBranches + b.TotalBranches);
    }

    /// <param name="Key">Its own name in the report, kept when it can't be assigned to a method.</param>
    /// <param name="Owner">The method its name points to, if any.</param>
    private sealed record GeneratedMethod(string Key, string? Owner, string File, IReadOnlyList<int> Lines, Counts Counts);
}
