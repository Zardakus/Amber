using Amber.Verification.Fixing;

namespace Amber.Verification.Tests.Fixing;

/// <summary>Messages copied from real xUnit v3 4.0.3 runs (the sandbox's pinned version), under pt-BR.</summary>
public class FailureMessageTests
{
    [Fact]
    public void ValuesDiffer()
    {
        var message = FailureMessage.Parse("Assert.Equal() Failure: Values differ\nExpected: 80\nActual:   75,00");

        Assert.Equal((FailureKind.EqualMismatch, "80", "75,00"), (message.Kind, message.Expected, message.Actual));
    }

    [Fact]
    public void StringsDiffer_KeepsTheEscapedRendering()
    {
        var message = FailureMessage.Parse("Assert.Equal() Failure: Strings differ\n                   ↓ (pos 8)\nExpected: \\\"12;Ana;1234.56\\\"\nActual:   \\\"12;Ana;1.234,56\\\"\n                   ↑ (pos 8)");

        Assert.Equal(FailureKind.EqualMismatch, message.Kind);
        Assert.Equal("\\\"12;Ana;1.234,56\\\"", message.Actual);
    }

    [Theory]
    [InlineData("Assert.True() Failure\nExpected: True\nActual:   False", FailureKind.BooleanMismatch)]
    [InlineData("Assert.False() Failure\nExpected: False\nActual:   True", FailureKind.BooleanMismatch)]
    [InlineData("Assert.IsType() Failure: Value is not the exact type\nExpected: typeof(System.ArgumentException)\nActual:   typeof(System.ArgumentNullException)", FailureKind.WrongExceptionType)]
    [InlineData("Assert.IsType() Failure: Value is null\nExpected: typeof(System.ArgumentException)\nActual:   null", FailureKind.NoException)]
    [InlineData("Assert.Contains() Failure: Item not found in collection", FailureKind.Other)]
    [InlineData(null, FailureKind.Other)]
    public void Kinds(string? text, FailureKind expected)
    {
        Assert.Equal(expected, FailureMessage.Parse(text).Kind);
    }

    [Fact]
    public void ThrownException_IsRecognizedWithItsType()
    {
        var message = FailureMessage.Parse("System.InvalidOperationException : Funcionario 7 nao encontrado");

        Assert.Equal(FailureKind.UnexpectedException, message.Kind);
        Assert.Equal("System.InvalidOperationException", message.ExceptionType);
    }
}
