using System.Text.RegularExpressions;

namespace Amber.Verification.Fixing;

public enum FailureKind
{
    /// <summary><c>Assert.Equal() Failure: Values differ</c> or <c>Strings differ</c>.</summary>
    EqualMismatch,

    /// <summary><c>Assert.True() Failure</c> or <c>Assert.False() Failure</c>.</summary>
    BooleanMismatch,

    /// <summary><c>Assert.IsType() Failure: Value is not the exact type</c>.</summary>
    WrongExceptionType,

    /// <summary><c>Assert.IsType() Failure: Value is null</c>: the code did not throw.</summary>
    NoException,

    /// <summary>The code under test threw (the message starts with the exception type).</summary>
    UnexpectedException,

    Other,
}

/// <summary>
/// An xUnit v3 failure message, split into its parts. <see cref="Expected"/> and <see cref="Actual"/> are the
/// raw rendered values: numbers in the test run's culture, strings as C# literals escaped once more.
/// </summary>
public sealed partial record FailureMessage(FailureKind Kind, string? Expected, string? Actual, string? ExceptionType, string Raw)
{
    public static FailureMessage Parse(string? message)
    {
        var raw = message ?? string.Empty;
        var firstLine = raw.Split('\n', 2)[0].Trim();
        var expected = Value(raw, "Expected");
        var actual = Value(raw, "Actual");

        var kind = firstLine switch
        {
            _ when firstLine.StartsWith("Assert.Equal() Failure", StringComparison.Ordinal) => FailureKind.EqualMismatch,
            _ when firstLine.StartsWith("Assert.True() Failure", StringComparison.Ordinal)
                || firstLine.StartsWith("Assert.False() Failure", StringComparison.Ordinal) => FailureKind.BooleanMismatch,
            _ when firstLine.StartsWith("Assert.IsType() Failure: Value is not the exact type", StringComparison.Ordinal) => FailureKind.WrongExceptionType,
            _ when firstLine.StartsWith("Assert.IsType() Failure: Value is null", StringComparison.Ordinal) => FailureKind.NoException,
            _ when ThrownException().IsMatch(firstLine) => FailureKind.UnexpectedException,
            _ => FailureKind.Other,
        };

        var exceptionType = kind == FailureKind.UnexpectedException ? ThrownException().Match(firstLine).Groups["type"].Value : null;
        return new FailureMessage(kind, expected, actual, exceptionType, raw);
    }

    private static string? Value(string message, string label)
    {
        foreach (var line in message.Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith(label + ":", StringComparison.Ordinal))
            {
                return trimmed[(label.Length + 1)..].Trim();
            }
        }

        return null;
    }

    /// <summary><c>System.FormatException : The input string...</c></summary>
    [GeneratedRegex(@"^(?<type>[A-Za-z_][\w.`+]*(?:Exception|Error)) : ")]
    private static partial Regex ThrownException();
}
