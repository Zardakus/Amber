using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;

namespace Amber.Analysis.Rules;

/// <summary>One pattern of a rule. Exactly one of <see cref="Member"/> or <see cref="Creates"/> is set.</summary>
/// <param name="Member">
/// A fully qualified member such as <c>System.DateTime.Now</c>, or <c>System.IO.File.*</c> for every member of a type.
/// </param>
/// <param name="Creates">A fully qualified type whose construction (<c>new</c>) matches, including derived types.</param>
/// <param name="WithoutArguments">With <see cref="Creates"/>: match only constructor calls with no arguments.</param>
public sealed record DependencyPattern(string? Member = null, string? Creates = null, bool WithoutArguments = false);

public sealed record DependencyRule(string Id, string Description, IReadOnlyList<DependencyPattern> Patterns);

/// <summary>
/// The configurable list of APIs that make a method untestable without refactoring.
/// The default list ships as an embedded JSON file; a custom file can replace it.
/// </summary>
public sealed class DependencyRuleSet
{
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly Dictionary<string, DependencyRule> _exactMembers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DependencyRule> _wholeTypes = new(StringComparer.Ordinal);
    private readonly List<(DependencyPattern Pattern, DependencyRule Rule)> _creations = [];

    private DependencyRuleSet(IReadOnlyList<DependencyRule> rules)
    {
        Rules = rules;
        foreach (var rule in rules)
        {
            foreach (var pattern in rule.Patterns)
            {
                if (pattern.Member is { } member)
                {
                    if (member.EndsWith(".*", StringComparison.Ordinal))
                    {
                        _wholeTypes[member[..^2]] = rule;
                    }
                    else
                    {
                        _exactMembers[member] = rule;
                    }
                }
                else
                {
                    _creations.Add((pattern, rule));
                }
            }
        }
    }

    public IReadOnlyList<DependencyRule> Rules { get; }

    public static DependencyRuleSet LoadDefault()
    {
        using var stream = typeof(DependencyRuleSet).Assembly.GetManifestResourceStream("Amber.Analysis.default-rules.json")
            ?? throw new InvalidOperationException("The default dependency rules resource is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd(), "default rules");
    }

    public static DependencyRuleSet LoadFromFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new AmberAnalysisException($"Rules file not found: {path}");
        }

        return Parse(File.ReadAllText(path), path);
    }

    public static DependencyRuleSet Parse(string json, string sourceName = "rules")
    {
        RulesDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<RulesDocument>(json, s_jsonOptions);
        }
        catch (JsonException ex)
        {
            throw new AmberAnalysisException($"Invalid JSON in {sourceName}: {ex.Message}", ex);
        }

        var rules = document?.Rules ?? throw new AmberAnalysisException($"{sourceName} has no \"rules\" array.");
        Validate(rules, sourceName);
        return new DependencyRuleSet(rules);
    }

    /// <summary>Returns the rule that forbids using <paramref name="member"/>, if any.</summary>
    internal DependencyRule? MatchMember(ISymbol member)
    {
        if (member.ContainingType is not { } containingType)
        {
            return null;
        }

        var typeName = SymbolNames.FullName(containingType);
        if (_exactMembers.TryGetValue($"{typeName}.{member.Name}", out var exact))
        {
            return exact;
        }

        return _wholeTypes.GetValueOrDefault(typeName);
    }

    /// <summary>Returns the rule that forbids constructing <paramref name="type"/> with this many arguments, if any.</summary>
    internal DependencyRule? MatchCreation(INamedTypeSymbol type, int argumentCount)
    {
        foreach (var (pattern, rule) in _creations)
        {
            if (pattern.WithoutArguments && argumentCount > 0)
            {
                continue;
            }

            for (var current = type; current is not null; current = current.BaseType)
            {
                if (SymbolNames.FullName(current) == pattern.Creates)
                {
                    return rule;
                }
            }
        }

        return null;
    }

    private static void Validate(IReadOnlyList<DependencyRule> rules, string sourceName)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Id))
            {
                throw new AmberAnalysisException($"{sourceName}: every rule needs an \"id\".");
            }

            if (!ids.Add(rule.Id))
            {
                throw new AmberAnalysisException($"{sourceName}: duplicate rule id \"{rule.Id}\".");
            }

            if (rule.Patterns is null || rule.Patterns.Count == 0)
            {
                throw new AmberAnalysisException($"{sourceName}: rule \"{rule.Id}\" has no patterns.");
            }

            foreach (var pattern in rule.Patterns)
            {
                var hasMember = !string.IsNullOrWhiteSpace(pattern.Member);
                var hasCreates = !string.IsNullOrWhiteSpace(pattern.Creates);
                if (hasMember == hasCreates)
                {
                    throw new AmberAnalysisException(
                        $"{sourceName}: each pattern of rule \"{rule.Id}\" needs exactly one of \"member\" or \"creates\".");
                }

                if (pattern.WithoutArguments && !hasCreates)
                {
                    throw new AmberAnalysisException(
                        $"{sourceName}: \"withoutArguments\" only applies to \"creates\" patterns (rule \"{rule.Id}\").");
                }
            }
        }
    }

    private sealed record RulesDocument([property: JsonPropertyName("rules")] List<DependencyRule>? Rules);
}
