using System.Text.Json;
using Amber.Analysis;
using Amber.Verification;
using Amber.Verification.Mutation;

namespace Amber.Verification.Tests.Mutation;

public class MutationScoreTests
{
    private static readonly string s_calc = Path.Combine(Path.GetTempPath(), "src", "Calc.cs");
    private static readonly string s_other = Path.Combine(Path.GetTempPath(), "src", "Other.cs");

    private const string Source = "class Calc\n{\n    int Days(int f) => f <= 14 ? 30 : 24;\n    void Log() { Write(\"x\"); }\n}\n";

    /// <summary>The shape of Stryker.NET 5's JSON report (mutation-testing-elements schema 2), trimmed.</summary>
    private static string Report() => JsonSerializer.Serialize(new
    {
        schemaVersion = "2",
        files = new Dictionary<string, object>
        {
            [s_calc] = new
            {
                language = "cs",
                source = Source,
                mutants = new object[]
                {
                    Mutant("1", "Killed", "Arithmetic mutation", "f + 14", 3, 24, 3, 31),
                    Mutant("2", "Survived", "Equality mutation", "f < 14", 3, 24, 3, 31),
                    Mutant("3", "Timeout", "Boolean mutation", "true", 3, 24, 3, 31),
                    Mutant("4", "NoCoverage", "Block removal mutation", "{}", 4, 16, 4, 31),
                    Mutant("5", "CompileError", "String mutation", "\"\"", 4, 24, 4, 27),
                    Mutant("6", "Ignored", "Statement mutation", ";", 4, 18, 4, 29),
                },
            },
            [s_other] = new
            {
                language = "cs",
                source = "class Other { }",
                mutants = new object[] { Mutant("7", "Survived", "Block removal mutation", "{}", 1, 13, 1, 16) },
            },
        },
    });

    private static object Mutant(string id, string status, string mutator, string replacement, int startLine, int startColumn, int endLine, int endColumn) => new
    {
        id,
        mutatorName = mutator,
        replacement,
        status,
        location = new { start = new { line = startLine, column = startColumn }, end = new { line = endLine, column = endColumn } },
    };

    [Fact]
    public void CountsTheClassFilesMutants_AndScoresDetectedOverValid()
    {
        var score = MutationScore.FromStrykerJson(Report(), [s_calc])!;

        Assert.Equal((1, 1, 1, 1, 1), (score.Killed, score.Timeout, score.Survived, score.NoCoverage, score.CompileErrors));
        Assert.Equal((2, 4), (score.Detected, score.Valid)); // compile errors and ignored mutants don't count
        Assert.Equal(0.5, score.Score);
    }

    [Fact]
    public void Survivors_ShowTheOriginalCodeNextToTheReplacement()
    {
        var score = MutationScore.FromStrykerJson(Report(), [s_calc])!;

        Assert.Equal(
            [
                new SurvivingMutant(3, "Equality mutation", "f <= 14", "f < 14", Covered: true),
                new SurvivingMutant(4, "Block removal mutation", "{ Write(\"x\"); }", "{}", Covered: false),
            ],
            score.Survivors);
    }

    [Fact]
    public void NoMutantInTheClassFiles_IsNoScore()
    {
        Assert.Null(MutationScore.FromStrykerJson(Report(), [Path.Combine(Path.GetTempPath(), "src", "Missing.cs")]));
    }

    [Fact]
    public void NothingValid_HasNoScore()
    {
        Assert.Null(new MutationScore(0, 0, 0, 0, 3, []).Score);
    }

    [Fact]
    public void Slice_SpansSeveralLines()
    {
        string[] lines = ["if (a)", "{", "    b();", "}"];

        Assert.Equal("{\n    b();\n}", MutationScore.Slice(lines, 2, 1, 4, 2));
        Assert.Equal("{ b(); }", MutationScore.OneLine(MutationScore.Slice(lines, 2, 1, 4, 2)));
    }

    [Fact]
    public void OneLine_ShortensLongCode()
    {
        var code = MutationScore.OneLine(new string('x', 100));

        Assert.Equal(80, code.Length);
        Assert.EndsWith("...", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Arguments_MutateOnlyTheClassDeclarations()
    {
        var project = Path.Combine(Path.GetTempPath(), "app");
        var declarations = new[]
        {
            new SourceSpan(Path.Combine(project, "Folha", "Calc.cs"), 120, 980),
            new SourceSpan(Path.Combine(project, "Folha", "Calc.Partial.cs"), 0, 40),
        };

        var arguments = MutationRunner.Arguments("App.csproj", project, "net10.0", declarations, "/out");

        Assert.Equal(["--test-runner", "mtp"], arguments[..2]);
        Assert.Contains("--target-framework", arguments);
        Assert.Equal("net10.0", arguments[arguments.IndexOf("--target-framework") + 1]);
        Assert.Equal(["**/Folha/Calc.cs{120..980}", "**/Folha/Calc.Partial.cs{0..40}"], arguments.Where((_, i) => i > 0 && arguments[i - 1] == "--mutate"));
        Assert.Equal("0", arguments[arguments.IndexOf("--break-at") + 1]);
    }

    [Fact]
    public async Task VisualBasic_IsSkipped_WithoutInstallingOrRunningStryker()
    {
        var project = Path.Combine(Path.GetTempPath(), "app", "App.vbproj");
        using var sandbox = Sandbox.Create(project, "net10.0");

        var outcome = await MutationRunner.RunAsync(sandbox, project, "net10.0", "Visual Basic", [], TestContext.Current.CancellationToken);

        Assert.Null(outcome.Score);
        Assert.Equal(MutationRunner.VisualBasicSkipped, outcome.Problem);
        Assert.Contains("stryker-net/issues/3666", outcome.Problem, StringComparison.Ordinal);
        Assert.False(MutationRunner.Supports("Visual Basic"));
        Assert.True(MutationRunner.Supports("C#"));
    }
}
