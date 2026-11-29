using Amber.Analysis.Rules;

namespace Amber.Analysis.Tests;

public class DependencyRuleSetTests
{
    [Fact]
    public void DefaultRules_LoadAndCoverThePrdList()
    {
        var rules = DependencyRuleSet.LoadDefault();

        var ids = rules.Rules.Select(r => r.Id).ToList();
        Assert.Contains("clock", ids);
        Assert.Contains("filesystem", ids);
        Assert.Contains("database", ids);
        Assert.Contains("network", ids);
        Assert.Contains("environment", ids);
        Assert.Contains("randomness", ids);
    }

    [Theory]
    [InlineData("""{ "rules": [ { "id": "", "description": "x", "patterns": [ { "member": "A.B" } ] } ] }""", "needs an \"id\"")]
    [InlineData("""{ "rules": [ { "id": "a", "description": "x", "patterns": [] } ] }""", "has no patterns")]
    [InlineData("""{ "rules": [ { "id": "a", "description": "x", "patterns": [ { "member": "A.B", "creates": "A" } ] } ] }""", "exactly one of")]
    [InlineData("""{ "rules": [ { "id": "a", "description": "x", "patterns": [ { "member": "A.B", "withoutArguments": true } ] } ] }""", "only applies to")]
    [InlineData("""{ "rules": [ { "id": "a", "description": "x", "patterns": [ { "member": "A.B" } ] }, { "id": "a", "description": "y", "patterns": [ { "member": "A.C" } ] } ] }""", "duplicate rule id")]
    [InlineData("""{ "nope": [] }""", "no \"rules\" array")]
    [InlineData("""{ not json""", "Invalid JSON")]
    public void InvalidRules_AreRejectedWithAClearMessage(string json, string expectedMessage)
    {
        var exception = Assert.Throws<AmberAnalysisException>(() => DependencyRuleSet.Parse(json));

        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CustomRules_ReplaceTheDefaults()
    {
        var rules = DependencyRuleSet.Parse("""
            {
              // comments are allowed
              "rules": [ { "id": "legacy-log", "description": "Writes the legacy log", "patterns": [ { "member": "App.Log.*" } ] } ]
            }
            """);

        var analysis = TestCompilation.Analyze("App.Worker", """
            using System;
            namespace App;
            public static class Log { public static void Write(string s) { } }
            public class Worker
            {
                public DateTime Run() { Log.Write("run"); return DateTime.Now; }
            }
            """, rules);

        var finding = Assert.Single(analysis.Method("Run").Findings);
        Assert.Equal("legacy-log", finding.RuleId);
        Assert.Equal("Log.Write", finding.Symbol);
    }
}
