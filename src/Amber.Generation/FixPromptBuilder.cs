using System.Text;
using Microsoft.Extensions.AI;

namespace Amber.Generation;

public enum TestProblem
{
    DoesNotCompile,
    Fails,
    Throws,
}

/// <param name="Name">The test method.</param>
/// <param name="Problem">What went wrong, which decides what the model may change.</param>
/// <param name="Details">Compiler errors, or the failure message with Expected and Actual.</param>
/// <param name="Source">The test method as it is now.</param>
public sealed record TestToFix(string Name, TestProblem Problem, string Details, string Source);

/// <summary>
/// Builds the follow-up message that asks the model to fix its own tests. The fix continues the conversation
/// (system, batch prompt, the model's reply, then this), so the model sees the code and what it wrote.
/// </summary>
public static class FixPromptBuilder
{
    private static readonly Lazy<string> s_fix = new(() => PromptBuilder.ReadTemplate("fix.md"));
    private static readonly Lazy<string> s_visualBasic = new(() => PromptBuilder.ReadTemplate("fix-visualbasic.md"));

    /// <param name="tests">The tests to fix, with what went wrong.</param>
    /// <param name="language">
    /// The language of the code under test, as Roslyn names it. For Visual Basic, the message reminds the model how C#
    /// calls the code before the failures; for C#, it is the same message as always.
    /// </param>
    public static ChatMessage Build(IEnumerable<TestToFix> tests, string language = "C#")
    {
        var failures = new StringBuilder();
        foreach (var test in tests)
        {
            var heading = test.Problem switch
            {
                TestProblem.DoesNotCompile => "does not compile",
                TestProblem.Fails => "fails",
                _ => "throws",
            };

            failures.Append("### `").Append(test.Name).Append("` ").Append(heading).Append("\n\n")
                .Append("```text\n").Append(test.Details.Trim()).Append("\n```\n\n")
                .Append("```csharp\n").Append(test.Source.Trim()).Append("\n```\n\n");
        }

        var details = failures.ToString().TrimEnd();
        if (language == PromptBuilder.VisualBasic)
        {
            details = s_visualBasic.Value.TrimEnd() + "\n\n" + details;
        }

        var text = s_fix.Value.Replace("{{Failures}}", details, StringComparison.Ordinal);
        return new ChatMessage(ChatRole.User, text.TrimEnd());
    }
}
