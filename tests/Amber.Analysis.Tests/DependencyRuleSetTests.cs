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
        Assert.Contains("configuration", ids);
        Assert.Contains("registry", ids);
        Assert.Contains("process", ids);
    }

    [Theory]
    [InlineData("_ = System.TimeProvider.System.GetUtcNow()", "clock")]
    [InlineData("_ = new PayrollContext()", "database")]
    [InlineData("_ = new LegacyContext()", "database")]
    [InlineData("_ = System.Net.WebRequest.Create(\"http://example.com\")", "network")]
    [InlineData("_ = new System.Net.Mail.SmtpClient()", "network")]
    [InlineData("_ = System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData)", "environment")]
    [InlineData("System.Environment.SetEnvironmentVariable(\"A\", \"B\")", "environment")]
    [InlineData("_ = System.IO.Path.GetTempPath()", "environment")]
    [InlineData("_ = System.Configuration.ConfigurationManager.AppSettings[\"key\"]", "configuration")]
    [InlineData("_ = Microsoft.Win32.Registry.GetValue(@\"HKEY_CURRENT_USER\\Software\", \"x\", null)", "registry")]
    [InlineData("_ = System.Diagnostics.Process.Start(\"notepad\")", "process")]
    [InlineData("_ = new System.Diagnostics.Process()", "process")]
    [InlineData("_ = System.IO.Path.GetRandomFileName()", "randomness")]
    public void DefaultRules_FlagCommonLegacyDependencies(string statement, string expectedRule)
    {
        // The configuration and Entity Framework types come from packages, so they are declared
        // here: rules match types by full name.
        var analysis = TestCompilation.Analyze("App.Worker", $$"""
            namespace System.Configuration
            {
                public static class ConfigurationManager
                {
                    public static System.Collections.Specialized.NameValueCollection AppSettings { get; } = new();
                }
            }
            namespace Microsoft.EntityFrameworkCore { public class DbContext { } }
            namespace System.Data.Entity { public class DbContext { } }
            namespace App
            {
                public class PayrollContext : Microsoft.EntityFrameworkCore.DbContext { }
                public class LegacyContext : System.Data.Entity.DbContext { }
                public class Worker
                {
                    public void Run() { {{statement}}; }
                }
            }
            """);

        var finding = Assert.Single(analysis.Method("Run").Findings);
        Assert.Equal(expectedRule, finding.RuleId);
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
