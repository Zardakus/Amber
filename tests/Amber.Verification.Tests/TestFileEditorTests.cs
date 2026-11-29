namespace Amber.Verification.Tests;

public class TestFileEditorTests
{
    private const string Source = """
        using System;
        using FluentAssertions;
        using Xunit;

        namespace App.Tests;

        public class CalcTests
        {
            [Fact]
            public void Add_Works()
            {
                // Act
                var result = 1 + 1;
                // Assert
                Assert.Equal(2, result);
            }

            [Fact]
            public void Broken_DoesNotCompile()
            {
                var result = Missing();
                Assert.Equal(1, result);
            }

            [Fact]
            public void Sub_Works()
            {
                Assert.Equal(0, 1 - 1);
            }
        }
        """;

    [Fact]
    public void TestMethods_ListsTheFacts()
    {
        Assert.Equal(["Add_Works", "Broken_DoesNotCompile", "Sub_Works"], TestFileEditor.TestMethods(Source));
    }

    [Fact]
    public void Locate_MapsErrorsToTheirTestMethodOrUsing()
    {
        // line 21 is `var result = Missing();`, line 2 is `using FluentAssertions;`
        var located = TestFileEditor.Locate(Source, [(21, 22), (2, 7)]);

        Assert.Equal(["Broken_DoesNotCompile"], located.Methods);
        Assert.Equal([2], located.UsingLines);
        Assert.False(located.HasUnfixableErrors);
    }

    [Fact]
    public void Locate_ErrorsOutsideMethodsAreUnfixable()
    {
        // line 7 is `public class CalcTests`
        Assert.True(TestFileEditor.Locate(Source, [(7, 14)]).HasUnfixableErrors);
        Assert.True(TestFileEditor.Locate(Source, [(999, 1)]).HasUnfixableErrors);
    }

    [Fact]
    public void RemoveMethodsAndUsings_LeavesTheRestIntact()
    {
        var pruned = TestFileEditor.RemoveUsingsOnLines(Source, [2]);
        pruned = TestFileEditor.RemoveMethods(pruned, ["Broken_DoesNotCompile"]);

        Assert.Equal(["Add_Works", "Sub_Works"], TestFileEditor.TestMethods(pruned));
        Assert.DoesNotContain("FluentAssertions", pruned, StringComparison.Ordinal);
        Assert.Contains("using Xunit;", pruned, StringComparison.Ordinal);
    }

    [Fact]
    public void KeepOnly_RemovesEveryOtherTest()
    {
        Assert.Equal(["Sub_Works"], TestFileEditor.TestMethods(TestFileEditor.KeepOnly(Source, ["Sub_Works"])));
    }

    [Fact]
    public void RenameClass_ChangesOnlyTheClassName()
    {
        var renamed = TestFileEditor.RenameClass(Source, "CalcTests_Batch01");

        Assert.Contains("public class CalcTests_Batch01", renamed, StringComparison.Ordinal);
        Assert.Equal(TestFileEditor.TestMethods(Source), TestFileEditor.TestMethods(renamed));
    }

    [Fact]
    public void Merge_CombinesUsingsAndMethods_AndRenamesDuplicates()
    {
        const string other = """
            using LegacyPayroll.Calculos;
            using Xunit;
            namespace Whatever.Tests;
            public class CalcTests_Batch02
            {
                [Fact]
                public void Add_Works() { Assert.True(true); }
            }
            """;

        var merged = TestFileEditor.Merge([TestFileEditor.RemoveUsingsOnLines(Source, [2]), other], "App.Tests", "CalcTests");

        Assert.Equal(["Add_Works", "Broken_DoesNotCompile", "Sub_Works", "Add_Works_2"], TestFileEditor.TestMethods(merged));
        Assert.StartsWith("using System;\nusing LegacyPayroll.Calculos;\nusing Xunit;\n", merged, StringComparison.Ordinal);
        Assert.Contains("\n\nnamespace App.Tests;\n\npublic class CalcTests\n{\n    [Fact]\n    public void Add_Works()\n    {\n        // Act\n", merged, StringComparison.Ordinal);
        Assert.Contains("    }\n\n    [Fact]\n    public void Broken_DoesNotCompile()", merged, StringComparison.Ordinal);
        Assert.Contains("    public void Add_Works_2() { Assert.True(true); }\n}\n", merged, StringComparison.Ordinal);
        Assert.Contains("// Assert", merged, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", merged, StringComparison.Ordinal);
    }
}
