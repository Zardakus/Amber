using Amber.Analysis;
using Amber.Generation;
using Amber.Verification.Coverage;
using Amber.Verification.Mutation;

namespace Amber.Core;

/// <param name="BatchSize">How many method names go into one prompt (overloads of a name always go together).</param>
/// <param name="MaxFixRounds">How many times per batch the LLM may be asked to fix failing tests. Deterministic fixes don't count.</param>
/// <param name="MaxTokens">Token budget for the whole run (input + output). When reached, no new batch or fix is started.</param>
/// <param name="Runs">How many times a passing test must pass in total (separate processes, the last under a different culture).</param>
/// <param name="KeepSandbox">Leave the sandbox directory on disk, for debugging.</param>
/// <param name="Coverage">Measure line and branch coverage of the class by the delivered tests (coverlet, informational).</param>
/// <param name="Mutation">Run mutation testing on the class with the delivered tests (Stryker.NET, slow, informational).</param>
public sealed record GenerateRequest(
    string ProjectPath,
    string ClassName,
    string OutputDirectory,
    LlmSettings Llm,
    string? MethodName = null,
    int BatchSize = 3,
    string? RulesPath = null,
    bool KeepSandbox = false,
    int MaxFixRounds = 3,
    long MaxTokens = 200_000,
    int Runs = 3,
    bool Coverage = true,
    bool Mutation = false);

public enum RejectionKind
{
    /// <summary>Asserts nothing worth keeping (see the triviality gate's rules).</summary>
    Trivial,

    /// <summary>Still failing or not compiling when the fix rounds or iterations ran out.</summary>
    DidNotConverge,

    /// <summary>Still failing when the token budget ran out.</summary>
    BudgetReached,

    /// <summary>Passed, then failed on a rerun (another process or another culture).</summary>
    Quarantined,

    /// <summary>Skipped or not run by the test runner.</summary>
    NotRun,
}

/// <summary>A generated test that was not delivered, and why.</summary>
public sealed record RejectedTest(string Name, string Reason, RejectionKind Kind = RejectionKind.DidNotConverge);

/// <param name="Generated">Tests in the model's first reply.</param>
/// <param name="Passed">Tests delivered from this batch.</param>
/// <param name="Delivered">The names of the delivered tests.</param>
/// <param name="FixRounds">LLM fix requests made for this batch.</param>
/// <param name="FixedWithoutLlm">Assertions corrected deterministically from the observed value.</param>
/// <param name="FixedByLlm">Delivered tests that needed an LLM fix first.</param>
/// <param name="GuardRejections">LLM fixes refused because they changed Arrange or Act.</param>
/// <param name="Quarantined">Tests that passed once and then failed on a rerun (non-deterministic or culture-dependent).</param>
/// <param name="Problem">Why the whole batch produced nothing (refusal, no code block, file does not compile...), if it did.</param>
public sealed record BatchOutcome(
    int Number,
    IReadOnlyList<string> Methods,
    int Generated,
    int Passed,
    IReadOnlyList<string> Delivered,
    int FixRounds,
    int FixedWithoutLlm,
    int FixedByLlm,
    int GuardRejections,
    IReadOnlyList<RejectedTest> Rejected,
    IReadOnlyList<RejectedTest> Quarantined,
    string? Problem,
    long InputTokens,
    long OutputTokens);

/// <param name="OutputFile">The delivered test file, or null when no test passed.</param>
/// <param name="BudgetReached">The token budget ran out, so some batches or fixes were not attempted.</param>
/// <param name="Coverage">Coverage of the class by the delivered tests, when measured.</param>
/// <param name="CoverageProblem">Why coverage is missing (not requested, no tests, tool unavailable...).</param>
/// <param name="Mutation">The mutation score of the class with the delivered tests, when measured.</param>
/// <param name="MutationProblem">Why the mutation score is missing.</param>
public sealed record GenerateResult(
    ClassAnalysis Analysis,
    IReadOnlyList<BatchOutcome> Batches,
    string? OutputFile,
    int AcceptedTests,
    string? Problem,
    string? SandboxDirectory,
    bool BudgetReached = false,
    ClassCoverage? Coverage = null,
    string? CoverageProblem = null,
    MutationScore? Mutation = null,
    string? MutationProblem = null)
{
    public long InputTokens => Batches.Sum(b => b.InputTokens);

    public long OutputTokens => Batches.Sum(b => b.OutputTokens);
}

/// <summary>Tokens spent so far in a run, against the budget from <c>--max-tokens</c>.</summary>
public sealed class TokenBudget(long max)
{
    public long Max { get; } = max;

    public long Used { get; private set; }

    public bool Exhausted => Used >= Max;

    public void Spend(LlmReply reply) => Used += reply.InputTokens + reply.OutputTokens;
}

/// <summary>A failure of the sandbox itself (for example, the packages could not be restored). The message is shown as is.</summary>
public sealed class AmberVerificationException(string message) : Exception(message);
