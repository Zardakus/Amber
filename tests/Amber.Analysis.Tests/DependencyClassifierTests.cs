using Amber.Analysis.Rules;

namespace Amber.Analysis.Tests;

public class DependencyClassifierTests
{
    [Fact]
    public void PureMethod_IsTestable()
    {
        var analysis = TestCompilation.Analyze("App.Calc", """
            namespace App;
            public class Calc
            {
                public int Add(int a, int b) => a + b;
            }
            """);

        var method = analysis.Method("Add");
        Assert.Equal(MethodCategory.Testable, method.Category);
        Assert.Empty(method.Findings);
    }

    [Fact]
    public void DirectClockRead_IsNotTestable_WithRuleAndLine()
    {
        var analysis = TestCompilation.Analyze("App.Clock", """
            using System;
            namespace App;
            public class Clock
            {
                public bool IsMorning()
                {
                    return DateTime.Now.Hour < 12;
                }
            }
            """);

        var method = analysis.Method("IsMorning");
        Assert.Equal(MethodCategory.NotTestable, method.Category);
        var finding = Assert.Single(method.Findings);
        Assert.Equal("clock", finding.RuleId);
        Assert.Equal("DateTime.Now", finding.Symbol);
        Assert.Equal(new SourceLocation("File0.cs", 7), finding.Location);
        Assert.Empty(finding.Via);
    }

    [Fact]
    public void ClockReadThroughPrivateHelper_ReportsTheCallChain()
    {
        var analysis = TestCompilation.Analyze("App.Calendar", """
            using System;
            namespace App;
            public class Calendar
            {
                public bool IsWeekend() => Today().DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                private DateTime Today() => Normalize(DateTime.Today);
                private static DateTime Normalize(DateTime value) => value.Date;
            }
            """);

        var finding = Assert.Single(analysis.Method("IsWeekend").Findings);
        Assert.Equal("DateTime.Today", finding.Symbol);
        Assert.Equal(["Today"], finding.Via);
    }

    [Fact]
    public void ClockReadThroughPropertyGetter_IsDetected()
    {
        var analysis = TestCompilation.Analyze("App.Stamp", """
            using System;
            namespace App;
            public class Stamp
            {
                private DateTime Now => DateTime.UtcNow;
                public string Create() => Now.ToString("O");
            }
            """);

        var finding = Assert.Single(analysis.Method("Create").Findings);
        Assert.Equal("DateTime.UtcNow", finding.Symbol);
        Assert.Equal(["Now"], finding.Via);
    }

    [Fact]
    public void CallIntoAnotherSourceClass_IsFollowed()
    {
        var analysis = TestCompilation.Analyze("App.Report", """
            namespace App;
            public class Report
            {
                public void Save(string text) => new Writer().Write(text);
            }
            public class Writer
            {
                public void Write(string text) => System.IO.File.WriteAllText("report.txt", text);
            }
            """);

        var finding = Assert.Single(analysis.Method("Save").Findings);
        Assert.Equal("filesystem", finding.RuleId);
        Assert.Equal("File.WriteAllText", finding.Symbol);
        Assert.Equal(["Write"], finding.Via);
    }

    [Fact]
    public void CallThroughInjectedInterface_IsNotFollowed()
    {
        var analysis = TestCompilation.Analyze("App.Service", """
            namespace App;
            public interface IStore { string Load(int id); }
            public class FileStore : IStore
            {
                public string Load(int id) => System.IO.File.ReadAllText(id + ".txt");
            }
            public class Service(IStore store)
            {
                public string Describe(int id) => "item " + store.Load(id);
            }
            """);

        Assert.Equal(MethodCategory.Testable, analysis.Method("Describe").Category);
        var dependency = Assert.Single(analysis.ConstructorDependencies);
        Assert.Equal(DependencyKind.Interface, dependency.Kind);
        Assert.True(dependency.IsMockable);
    }

    [Fact]
    public void UnseededRandom_IsNotTestable_ButSeededRandomIs()
    {
        var analysis = TestCompilation.Analyze("App.Dice", """
            using System;
            namespace App;
            public class Dice
            {
                public int Roll() => new Random().Next(1, 7);
                public int RollSeeded(int seed) => new Random(seed).Next(1, 7);
            }
            """);

        Assert.Equal("randomness", Assert.Single(analysis.Method("Roll").Findings).RuleId);
        Assert.Equal(MethodCategory.Testable, analysis.Method("RollSeeded").Category);
    }

    [Fact]
    public void CreatesPattern_MatchesDerivedTypes()
    {
        var rules = DependencyRuleSet.Parse("""
            { "rules": [ { "id": "infra", "description": "Infrastructure", "patterns": [ { "creates": "App.Connection" } ] } ] }
            """);

        var analysis = TestCompilation.Analyze("App.Repo", """
            namespace App;
            public class Connection { }
            public class SqlLikeConnection : Connection { }
            public class Repo
            {
                public object Open() => new SqlLikeConnection();
            }
            """, rules);

        var finding = Assert.Single(analysis.Method("Open").Findings);
        Assert.Equal("infra", finding.RuleId);
        Assert.Equal("new SqlLikeConnection", finding.Symbol);
    }

    [Fact]
    public void MutualRecursion_Terminates()
    {
        var analysis = TestCompilation.Analyze("App.Parity", """
            namespace App;
            public class Parity
            {
                public bool IsEven(int n) => n == 0 || IsOdd(n - 1);
                public bool IsOdd(int n) => n != 0 && IsEven(n - 1);
            }
            """);

        Assert.All(analysis.Methods, m => Assert.Equal(MethodCategory.Testable, m.Category));
    }

    [Fact]
    public void ProblematicFieldInitializer_MakesInstanceMethodsUntestable_ButNotStaticOnes()
    {
        var analysis = TestCompilation.Analyze("App.Session", """
            using System;
            namespace App;
            public class Session
            {
                private readonly DateTime _started = DateTime.Now;
                public bool IsOld() => false;
                public static int Twice(int x) => x * 2;
            }
            """);

        var finding = Assert.Single(analysis.Method("IsOld").Findings);
        Assert.Equal("DateTime.Now", finding.Symbol);
        Assert.Equal(["field initializer"], finding.Via);
        Assert.Equal(MethodCategory.Testable, analysis.Method("Twice").Category);
    }

    [Fact]
    public void OneCleanConstructor_IsEnoughToConstruct()
    {
        var analysis = TestCompilation.Analyze("App.Exporter", """
            namespace App;
            public class Exporter
            {
                private readonly string _text;
                public Exporter() { _text = System.IO.File.ReadAllText("seed.txt"); }
                public Exporter(string text) { _text = text; }
                public int Length() => _text.Length;
            }
            """);

        Assert.Equal(MethodCategory.Testable, analysis.Method("Length").Category);
        Assert.Empty(analysis.ConstructionFindings);
    }

    [Fact]
    public void OnlyProblematicConstructors_MakeInstanceMethodsUntestable()
    {
        var analysis = TestCompilation.Analyze("App.Exporter", """
            namespace App;
            public class Exporter
            {
                private readonly string _text;
                public Exporter() { _text = System.IO.File.ReadAllText("seed.txt"); }
                public int Length() => _text.Length;
            }
            """);

        var finding = Assert.Single(analysis.Method("Length").Findings);
        Assert.Equal("File.ReadAllText", finding.Symbol);
        Assert.Equal(["constructor"], finding.Via);
    }

    [Fact]
    public void ClassWithoutPublicConstructor_IsReported()
    {
        var analysis = TestCompilation.Analyze("App.Singleton", """
            namespace App;
            public class Singleton
            {
                private Singleton() { }
                public static Singleton Instance { get; } = new();
                public int Value() => 42;
            }
            """);

        Assert.Equal("no-public-constructor", Assert.Single(analysis.Method("Value").Findings).RuleId);
    }

    [Fact]
    public void EnvironmentNewLine_IsNotFlagged()
    {
        var analysis = TestCompilation.Analyze("App.Text", """
            namespace App;
            public class Text
            {
                public string Lines(string a, string b) => a + System.Environment.NewLine + b;
            }
            """);

        Assert.Equal(MethodCategory.Testable, analysis.Method("Lines").Category);
    }

    [Fact]
    public void PrimaryConstructor_IsNotTheWholeClass()
    {
        // A primary constructor is declared by its type: the methods of the type are not constructor code.
        var analysis = TestCompilation.Analyze("App.Stamp", """
            namespace App;
            public class Stamp(string format)
            {
                public string Format() => format;
                public string Now() => System.DateTime.Now.ToString(format);
            }
            """);

        Assert.Equal(MethodCategory.Testable, analysis.Method("Format").Category);
        Assert.Empty(analysis.ConstructionFindings);
        var finding = Assert.Single(analysis.Method("Now").Findings);
        Assert.Empty(finding.Via);
    }

    [Fact]
    public void PrimaryConstructorBaseCall_IsFollowed()
    {
        var analysis = TestCompilation.Analyze("App.Derived", """
            namespace App;
            public class Base
            {
                private readonly System.DateTime _created;
                public Base(int seed) { _created = System.DateTime.Now.AddDays(seed); }
            }
            public class Derived(int seed) : Base(seed)
            {
                public int Twice() => seed * 2;
            }
            """);

        var finding = Assert.Single(analysis.Method("Twice").Findings);
        Assert.Equal("DateTime.Now", finding.Symbol);
        Assert.Equal(["constructor", "base"], finding.Via);
    }
}
