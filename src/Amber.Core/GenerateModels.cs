using Amber.Analysis;
using Amber.Generation;

namespace Amber.Core;

/// <param name="BatchSize">How many method names go into one prompt (overloads of a name always go together).</param>
/// <param name="KeepSandbox">Leave the sandbox directory on disk, for debugging.</param>
public sealed record GenerateRequest(
    string ProjectPath,
    string ClassName,
    string OutputDirectory,
    LlmSettings Llm,
    string? MethodName = null,
    int BatchSize = 3,
    string? RulesPath = null,
    bool KeepSandbox = false);

/// <summary>A generated test that was not delivered, and why.</summary>
public sealed record RejectedTest(string Name, string Reason);

/// <param name="Problem">Why the whole batch produced nothing (refusal, no code block, file does not compile...), if it did.</param>
public sealed record BatchOutcome(
    int Number,
    IReadOnlyList<string> Methods,
    int Generated,
    int Compiled,
    int Passed,
    IReadOnlyList<RejectedTest> Rejected,
    string? Problem,
    long InputTokens,
    long OutputTokens);

/// <param name="OutputFile">The delivered test file, or null when no test passed.</param>
public sealed record GenerateResult(
    ClassAnalysis Analysis,
    IReadOnlyList<BatchOutcome> Batches,
    string? OutputFile,
    int AcceptedTests,
    string? Problem,
    string? SandboxDirectory)
{
    public long InputTokens => Batches.Sum(b => b.InputTokens);

    public long OutputTokens => Batches.Sum(b => b.OutputTokens);
}

/// <summary>A failure of the sandbox itself (for example, the packages could not be restored). The message is shown as is.</summary>
public sealed class AmberVerificationException(string message) : Exception(message);
