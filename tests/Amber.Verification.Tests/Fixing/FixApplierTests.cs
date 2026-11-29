using Amber.Verification.Fixing;

namespace Amber.Verification.Tests.Fixing;

public class FixApplierTests
{
    private const string Source = """
        using Xunit;
        namespace App.Tests;
        public class CalcTests_Batch01
        {
            [Fact]
            public void Broken_DoesNotCompile()
            {
                // Act
                var result = Calc.Missing(1);
                // Assert
                Assert.Equal(1, result);
            }

            [Fact]
            public void Wrong_Fails()
            {
                // Act
                var result = Calc.Twice(2);
                // Assert
                Assert.Equal(5, result);
            }

            [Fact]
            public void Untouched_Passes()
            {
                // Act
                var result = Calc.Twice(1);
                // Assert
                Assert.Equal(2, result);
            }
        }
        """;

    [Fact]
    public void CompileFixes_MayChangeAnything_BehaviorFixesOnlyTheAssert()
    {
        const string reply = """
            public class Whatever
            {
                [Fact]
                public void Broken_DoesNotCompile()
                {
                    // Act
                    var result = Calc.Twice(1);
                    // Assert
                    Assert.Equal(2, result);
                }

                [Fact]
                public void Wrong_Fails()
                {
                    // Act
                    var result = Calc.Twice(3);
                    // Assert
                    Assert.Equal(6, result);
                }
            }
            """;

        var outcome = FixApplier.Apply(Source, Requested(), reply);

        Assert.Equal(["Broken_DoesNotCompile"], outcome.Applied);
        Assert.Contains("changed the Act section", outcome.Rejected["Wrong_Fails"], StringComparison.Ordinal);
        Assert.Contains("Calc.Twice(1)", FixApplier.MethodSource(outcome.Source, "Broken_DoesNotCompile"), StringComparison.Ordinal);
        Assert.Contains("Assert.Equal(5, result);", FixApplier.MethodSource(outcome.Source, "Wrong_Fails"), StringComparison.Ordinal);
        Assert.Contains("Untouched_Passes", outcome.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void BareMethodsWithoutAClass_AreAccepted()
    {
        const string reply = """
            [Fact]
            public void Wrong_Fails()
            {
                // Act
                var result = Calc.Twice(2);
                // Assert
                Assert.Equal(4, result);
            }
            """;

        var outcome = FixApplier.Apply(Source, Requested(), reply);

        Assert.Equal(["Wrong_Fails"], outcome.Applied);
        Assert.Contains("Assert.Equal(4, result);", outcome.Source, StringComparison.Ordinal);
        Assert.Equal("the fix did not include this test", outcome.Rejected["Broken_DoesNotCompile"]);
    }

    [Fact]
    public void MethodSource_ReturnsTheWholeDeclaration()
    {
        var method = FixApplier.MethodSource(Source, "Wrong_Fails");

        Assert.StartsWith("[Fact]", method?.TrimStart(), StringComparison.Ordinal);
        Assert.Contains("Assert.Equal(5, result);", method, StringComparison.Ordinal);
    }

    [Fact]
    public void AddMethods_PutsParkedTestsBackIntoTheClass()
    {
        var without = TestFileEditor.RemoveMethods(Source, ["Broken_DoesNotCompile"]);

        var restored = TestFileEditor.AddMethods(without, [FixApplier.MethodSource(Source, "Broken_DoesNotCompile")!]);

        Assert.Equal(["Wrong_Fails", "Untouched_Passes", "Broken_DoesNotCompile"], TestFileEditor.TestMethods(restored));
    }

    private static Dictionary<string, FixReason> Requested() => new()
    {
        ["Broken_DoesNotCompile"] = FixReason.Compile,
        ["Wrong_Fails"] = FixReason.Behavior,
    };
}
