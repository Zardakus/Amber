using Amber.Verification.Quality;

namespace Amber.Verification.Tests.Quality;

public class TrivialityGateTests
{
    [Fact]
    public void ARealCharacterizationTest_IsKept()
    {
        Assert.Empty(TrivialityGate.Find(File("""
            // Arrange
            var calc = new Calc();

            // Act
            var result = calc.Total(1000m);

            // Assert
            Assert.Equal(75.00m, result);
            """)));
    }

    [Fact]
    public void AnExceptionTestThatChecksTheType_IsKept()
    {
        Assert.Empty(TrivialityGate.Find(File("""
            // Act
            var exception = Record.Exception(() => Cpf.Format("1"));

            // Assert
            var argument = Assert.IsType<ArgumentException>(exception);
            Assert.Equal("cpf", argument.ParamName);
            """)));
    }

    [Fact]
    public void AMockVerification_IsAnAssertion()
    {
        Assert.Empty(TrivialityGate.Find(File("""
            // Arrange
            var repo = Substitute.For<IRepo>();
            var service = new Service(repo);

            // Act
            service.Save(7);

            // Assert
            repo.Received(1).Store(7);
            """)));
    }

    [Theory]
    [InlineData("// Arrange\nvar calc = new Calc();\nvar result = calc.Total(1m);\nAssert.Equal(1m, result);", TrivialityRule.NoSections)]
    [InlineData("// Act\nvar result = new Calc().Total(1m);\n// Assert\nConsole.WriteLine(result);", TrivialityRule.NoAssertion)]
    [InlineData("// Act\nvar result = new Calc().Total(1m);\n// Assert\nAssert.True(true);", TrivialityRule.ConstantAssertion)]
    [InlineData("// Act\nvar result = new Calc().Total(1m);\n// Assert\nAssert.Equal(1, 1);", TrivialityRule.ConstantAssertion)]
    [InlineData("// Act\nvar result = new Calc().Total(1m);\n// Assert\nAssert.Equal(result, result);", TrivialityRule.ConstantAssertion)]
    [InlineData("// Act\nvar result = new Calc().Describe(1m);\n// Assert\nAssert.NotNull(result);\nAssert.IsType<string>(result);", TrivialityRule.TypeOrNullOnly)]
    [InlineData("// Act\nvar exception = Record.Exception(() => new Calc().Total(-1m));\n// Assert\nAssert.NotNull(exception);", TrivialityRule.TypeOrNullOnly)]
    [InlineData("// Arrange\nvar expected = 75m;\n// Act\nvar result = new Calc().Total(1000m);\n// Assert\nAssert.Equal(75m, expected);", TrivialityRule.IndependentOfAct)]
    [InlineData("// Act\nCalc.Reset();\n// Assert\nAssert.Equal(0, Calc.Count);", TrivialityRule.IndependentOfAct)]
    public void TrivialTests_AreRejectedWithTheirRule(string body, TrivialityRule expected)
    {
        var found = Assert.Single(TrivialityGate.Find(File(body)));

        Assert.Equal(expected, found.Rule);
        Assert.Equal("Test1", found.Name);
    }

    [Fact]
    public void ADuplicate_KeepsTheFirstAndRejectsTheSecond()
    {
        const string body = "// Act\nvar result = new Calc().Total(1m);\n// Assert\nAssert.Equal(0.08m, result);";
        const string sameActOtherAssert = "// Act\nvar result = new Calc().Total(1m);\n\n// Assert\nAssert.True(result > 0);";

        var found = Assert.Single(TrivialityGate.Find(File(body, sameActOtherAssert)));

        Assert.Equal(("Test2", TrivialityRule.Duplicate), (found.Name, found.Rule));
        Assert.Contains("Test1", found.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void SameActWithDifferentArrange_IsNotADuplicate()
    {
        Assert.Empty(TrivialityGate.Find(File(
            "// Arrange\nvar input = 1m;\n// Act\nvar result = new Calc().Total(input);\n// Assert\nAssert.Equal(0.08m, result);",
            "// Arrange\nvar input = 2m;\n// Act\nvar result = new Calc().Total(input);\n// Assert\nAssert.Equal(0.15m, result);")));
    }

    /// <summary>A test class with one [Fact] per body, named Test1, Test2...</summary>
    private static string File(params string[] bodies)
    {
        var methods = bodies.Select((body, i) => $$"""
                [Fact]
                public void Test{{i + 1}}()
                {
            {{string.Join('\n', body.Split('\n').Select(line => "        " + line))}}
                }
            """);
        return $$"""
            using System;
            using Xunit;
            namespace App.Tests;
            public class CalcTests
            {
            {{string.Join("\n\n", methods)}}
            }
            """;
    }
}
