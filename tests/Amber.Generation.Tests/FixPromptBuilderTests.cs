using Microsoft.Extensions.AI;

namespace Amber.Generation.Tests;

public class FixPromptBuilderTests
{
    [Fact]
    public void Build_ListsEachTestWithItsProblemDetailsAndSource()
    {
        var message = FixPromptBuilder.Build(
        [
            new TestToFix("A_DoesNotCompile", TestProblem.DoesNotCompile, "CS1061: 'Calc' does not contain 'Missing'", "[Fact]\npublic void A_DoesNotCompile() { }"),
            new TestToFix("B_Fails", TestProblem.Fails, "Assert.Equal() Failure: Values differ\nExpected: [1]\nActual:   [2]", "[Fact]\npublic void B_Fails() { }"),
            new TestToFix("C_Throws", TestProblem.Throws, "System.FormatException : bad input", "[Fact]\npublic void C_Throws() { }"),
        ]);

        Assert.Equal(ChatRole.User, message.Role);
        Assert.Contains("### `A_DoesNotCompile` does not compile", message.Text, StringComparison.Ordinal);
        Assert.Contains("### `B_Fails` fails", message.Text, StringComparison.Ordinal);
        Assert.Contains("### `C_Throws` throws", message.Text, StringComparison.Ordinal);
        Assert.Contains("CS1061", message.Text, StringComparison.Ordinal);
        Assert.Contains("public void B_Fails() { }", message.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_StatesWhatEachKindOfFixMayChange()
    {
        var text = FixPromptBuilder.Build([new TestToFix("T", TestProblem.Fails, "x", "y")]).Text;

        Assert.Contains("keep the Arrange and Act sections exactly as they are", text, StringComparison.Ordinal);
        Assert.Contains("Record.Exception", text, StringComparison.Ordinal);
        Assert.Contains("the test is wrong and the code is right", text, StringComparison.Ordinal);
    }
}
