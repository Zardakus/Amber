namespace Amber.Generation.Tests;

public class GeneratedTestFileTests
{
    [Fact]
    public void TryParse_ExtractsTheCodeBlockAndItsFacts()
    {
        const string reply = """
            Here are the tests.

            ```csharp
            using Xunit;
            namespace App.Tests;
            public class CalcTests
            {
                [Fact]
                public void Add_TwoNumbers_ReturnsSum() { }

                [Xunit.Fact]
                public void Add_Zero_ReturnsSame() { }

                [Theory]
                public void NotAFact(int x) { }

                private static int Helper() => 1;
            }
            ```
            """;

        var file = GeneratedTestFile.TryParse(reply, out var problem);

        Assert.Null(problem);
        Assert.NotNull(file);
        Assert.Equal(["Add_TwoNumbers_ReturnsSum", "Add_Zero_ReturnsSame"], file.TestMethods);
        Assert.StartsWith("using Xunit;", file.Source, StringComparison.Ordinal);
        Assert.DoesNotContain("```", file.Source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("```cs\nclass A { [Fact] public void T() { } }\n```")]
    [InlineData("```CSharp\r\nclass A { [Fact] public void T() { } }\r\n```")]
    public void TryParse_AcceptsCommonFenceSpellings(string reply)
    {
        Assert.NotNull(GeneratedTestFile.TryParse(reply, out _));
    }

    [Theory]
    [InlineData("No code here.", "no ```csharp code block")]
    [InlineData("```csharp\nnamespace A;\n```", "has no class")]
    [InlineData("```csharp\nclass A { public void T() { } }\n```", "no [Fact] methods")]
    public void TryParse_ExplainsWhyAReplyIsUnusable(string reply, string expected)
    {
        var file = GeneratedTestFile.TryParse(reply, out var problem);

        Assert.Null(file);
        Assert.Contains(expected, problem, StringComparison.Ordinal);
    }
}
