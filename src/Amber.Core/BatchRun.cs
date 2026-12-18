using System.Globalization;
using Amber.Analysis;
using Amber.Generation;
using Amber.Verification;
using Amber.Verification.Fixing;
using Amber.Verification.Quality;
using Microsoft.Extensions.AI;

namespace Amber.Core;

/// <summary>
/// One batch: prompt, reply, then the loop. Each iteration builds the file (setting aside tests that don't
/// compile), runs it, fixes scalar assertion failures from the observed value, and sends what is left to the LLM,
/// whose behavior fixes must pass the Arrange/Act guard. Tests that converge are rerun to catch non-determinism.
/// </summary>
internal sealed class BatchRun(
    int number,
    int total,
    IReadOnlyList<string> methods,
    AnalyzedClass target,
    Sandbox sandbox,
    GenerateRequest request,
    TokenBudget budget,
    IChatClient chat,
    IProgress<string>? progress)
{
    /// <summary>Iterations of build-run-fix per batch; deterministic fixes can take several (one assertion at a time).</summary>
    private const int MaxIterations = 10;

    /// <summary>Rounds of "set aside the tests with compiler errors, build again" inside one iteration.</summary>
    private const int MaxParkRounds = 3;

    private static readonly CultureInfo s_primaryCulture = CultureInfo.CurrentCulture;

    private readonly List<ChatMessage> _conversation = [];
    private readonly List<RejectedTest> _rejected = [];
    private readonly List<RejectedTest> _quarantined = [];
    private readonly Dictionary<string, string> _lastProblem = new(StringComparer.Ordinal);
    private readonly HashSet<string> _llmFixed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Line, string Description)> _deterministicallyFixed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _notes = new(StringComparer.Ordinal);
    private long _inputTokens;
    private long _outputTokens;
    private int _generated;
    private int _fixRounds;
    private int _fixedWithoutLlm;
    private int _guardRejections;

    public string FileName { get; } = $"Batch{number:00}.cs";

    public bool StoppedByBudget { get; private set; }

    private string ClassName => $"{PromptBuilder.TestClassName(target)}_Batch{number:00}";

    private string QualifiedClassName => $"{PromptBuilder.TestNamespace(target)}.{ClassName}";

    public async Task<BatchOutcome> RunAsync(CancellationToken cancellationToken)
    {
        progress?.Report($"Batch {number}/{total}: {string.Join(", ", methods)}. Asking {request.Llm.Model}...");
        if (budget.Exhausted)
        {
            StoppedByBudget = true;
            return Fail($"Token budget reached ({budget.Used:N0} of {budget.Max:N0}) before this batch.");
        }

        _conversation.AddRange(PromptBuilder.Build(target, target.BuildContext(methods.ToList())));
        var (reply, error) = await AskAsync(cancellationToken).ConfigureAwait(false);
        if (reply is null)
        {
            return Fail(error!);
        }

        if (reply.WasRefused)
        {
            return Fail("The model refused the request.");
        }

        if (GeneratedTestFile.TryParse(reply.Text, out var problem) is not { } file)
        {
            return Fail(reply.WasTruncated ? $"The reply was cut off at {request.Llm.MaxOutputTokens} output tokens. {problem}" : problem!);
        }

        _generated = file.TestMethods.Count;

        // Trivial tests go before any build: no fix round is spent on a test that asserts nothing.
        var initial = RejectTrivial(TestFileEditor.RenameClass(file.Source, ClassName));
        var converged = await ConvergeAsync(initial, cancellationToken).ConfigureAwait(false);
        if (converged.Problem is not null)
        {
            sandbox.DeleteTestFile(FileName);
            return Fail(converged.Problem);
        }

        // Again after the loop: an LLM fix may have turned a real assertion into a trivial one.
        var source = await QuarantineAsync(RejectTrivial(converged.Source!), cancellationToken).ConfigureAwait(false);
        var passed = TestFileEditor.TestMethods(source);
        if (passed.Count == 0)
        {
            sandbox.DeleteTestFile(FileName);
        }
        else
        {
            sandbox.WriteTestFile(FileName, source);
        }

        progress?.Report($"  {passed.Count} of {_generated} delivered ({_fixedWithoutLlm} assertions fixed without the LLM, {_fixRounds} LLM fix rounds, {_quarantined.Count} quarantined).");
        return new BatchOutcome(
            number, methods, _generated, passed.Count, passed, _fixRounds, _fixedWithoutLlm,
            passed.Count(_llmFixed.Contains), _guardRejections, _rejected, _quarantined, null, _inputTokens, _outputTokens);
    }

    /// <summary>The build-run-fix loop. Returns the file with only passing tests, or a problem for the whole batch.</summary>
    private async Task<(string? Source, string? Problem)> ConvergeAsync(string source, CancellationToken cancellationToken)
    {
        for (var iteration = 0; iteration < MaxIterations; iteration++)
        {
            var compiled = await CompileAsync(source, cancellationToken).ConfigureAwait(false);
            if (compiled.Problem is not null)
            {
                return (null, compiled.Problem);
            }

            source = compiled.Source!;
            var parked = compiled.Parked;
            if (parked.Count == 0 && TestFileEditor.TestMethods(source).Count == 0)
            {
                return (source, null); // every test was dropped or quarantined
            }

            var run = await sandbox.RunTestsAsync(QualifiedClassName, cancellationToken, s_primaryCulture).ConfigureAwait(false);
            if (run.Problem is not null)
            {
                return (null, run.Problem);
            }

            var failures = run.Results.Where(r => r.Outcome != TestOutcome.Passed).ToList();
            var changedNow = 0;
            var toFix = new List<TestToFix>();
            foreach (var failure in failures)
            {
                if (failure.Outcome != TestOutcome.Failed)
                {
                    source = Drop(source, failure.Method, failure.Outcome.ToString().ToLowerInvariant(), RejectionKind.NotRun);
                    changedNow++;
                    continue;
                }

                // A value we already corrected from what we observed changed again: the code isn't deterministic.
                if (failure.FailingLine(FileName) is { } failingLine
                    && _deterministicallyFixed.TryGetValue(failure.Method, out var fixedAt)
                    && fixedAt.Line == failingLine)
                {
                    _quarantined.Add(new RejectedTest(failure.Method, $"non-deterministic: the observed value changed between runs ({fixedAt.Description}, then {FirstLines(failure.FailureMessage, 3)})", RejectionKind.Quarantined));
                    source = TestFileEditor.RemoveMethods(source, [failure.Method]);
                    changedNow++;
                    continue;
                }

                if (AssertionFixer.TryFix(source, failure, FileName, s_primaryCulture) is { } fix)
                {
                    source = fix.Source;
                    _fixedWithoutLlm++;
                    changedNow++;
                    if (failure.FailingLine(FileName) is { } line)
                    {
                        _deterministicallyFixed[failure.Method] = (line, fix.Description);
                    }

                    continue;
                }

                var message = FailureMessage.Parse(failure.FailureMessage);
                var problem = message.Kind == FailureKind.UnexpectedException ? TestProblem.Throws : TestProblem.Fails;
                _lastProblem[failure.Method] = $"{(problem == TestProblem.Throws ? "throws" : "fails")}: {FirstLines(failure.FailureMessage, 3)}";
                toFix.Add(new TestToFix(failure.Method, problem, failure.FailureMessage ?? string.Empty, FixApplier.MethodSource(source, failure.Method) ?? string.Empty));
            }

            foreach (var (name, (methodSource, errors)) in parked)
            {
                _lastProblem[name] = $"does not compile: {errors.Split('\n')[0]}";
                toFix.Add(new TestToFix(name, TestProblem.DoesNotCompile, errors, methodSource));
            }

            if (toFix.Count == 0)
            {
                if (changedNow == 0)
                {
                    return (source, null); // built and run exactly as it is: everything passes
                }

                continue; // rebuild and verify the deterministic fixes
            }

            if (_fixRounds >= request.MaxFixRounds || budget.Exhausted)
            {
                StoppedByBudget |= budget.Exhausted;
                var why = budget.Exhausted ? "token budget reached" : $"did not converge after {_fixRounds} LLM fix rounds";
                foreach (var test in toFix)
                {
                    source = Drop(source, test.Name, $"{why}; last problem: {_lastProblem[test.Name]}{Notes(test.Name)}", budget.Exhausted ? RejectionKind.BudgetReached : RejectionKind.DidNotConverge);
                }

                continue; // verify what is left (it may include deterministic fixes)
            }

            source = await AskForFixesAsync(TestFileEditor.AddMethods(source, parked.Values.Select(p => p.Source)), toFix, cancellationToken).ConfigureAwait(false);
        }

        // Out of iterations: keep only what passes now.
        var final = await CompileAsync(source, cancellationToken).ConfigureAwait(false);
        if (final.Problem is not null)
        {
            return (null, final.Problem);
        }

        source = final.Source!;
        foreach (var (name, _) in final.Parked)
        {
            _rejected.Add(new RejectedTest(name, $"did not converge; last problem: {_lastProblem.GetValueOrDefault(name, "does not compile")}{Notes(name)}"));
        }

        var last = await sandbox.RunTestsAsync(QualifiedClassName, cancellationToken, s_primaryCulture).ConfigureAwait(false);
        var dropped = false;
        foreach (var failure in last.Results.Where(r => r.Outcome != TestOutcome.Passed))
        {
            source = Drop(source, failure.Method, $"did not converge; last problem: {FirstLines(failure.FailureMessage, 3)}");
            dropped = true;
        }

        if (dropped || final.Parked.Count > 0)
        {
            // Rebuild so the binary the reruns use matches the file.
            sandbox.WriteTestFile(FileName, source);
            await sandbox.BuildAsync(cancellationToken).ConfigureAwait(false);
        }

        return (source, null);
    }

    /// <summary>Asks the LLM to fix the given tests (continuing the conversation) and applies what passes the guard.</summary>
    private async Task<string> AskForFixesAsync(string source, IReadOnlyList<TestToFix> toFix, CancellationToken cancellationToken)
    {
        _fixRounds++;
        progress?.Report($"  Fix round {_fixRounds}: asking the model to fix {toFix.Count} test(s)...");
        _conversation.Add(FixPromptBuilder.Build(toFix, target.Result.Language));

        var (reply, error) = await AskAsync(cancellationToken).ConfigureAwait(false);
        var code = reply is null ? null : GeneratedTestFile.ExtractCode(reply.Text);
        if (code is null)
        {
            var why = error ?? "the fix reply had no ```csharp code block";
            foreach (var test in toFix)
            {
                Note(test.Name, $"fix round {_fixRounds}: {why}");
            }

            return source;
        }

        var requested = toFix.ToDictionary(t => t.Name, t => t.Problem == TestProblem.DoesNotCompile ? FixReason.Compile : FixReason.Behavior);
        var outcome = FixApplier.Apply(source, requested, code);
        _llmFixed.UnionWith(outcome.Applied);
        foreach (var (name, reason) in outcome.Rejected)
        {
            if (reason.StartsWith("guard:", StringComparison.Ordinal))
            {
                _guardRejections++;
            }

            Note(name, $"fix round {_fixRounds} rejected: {reason}");
        }

        return outcome.Source;
    }

    /// <summary>
    /// Builds the file. Tests with compiler errors are set aside (with their errors) so the rest can still run;
    /// unresolved usings are removed. Errors outside any test fail the batch.
    /// </summary>
    private async Task<(string? Source, Dictionary<string, (string Source, string Errors)> Parked, string? Problem)> CompileAsync(
        string source, CancellationToken cancellationToken)
    {
        var parked = new Dictionary<string, (string Source, string Errors)>(StringComparer.Ordinal);
        for (var round = 0; round <= MaxParkRounds; round++)
        {
            sandbox.WriteTestFile(FileName, source);
            var build = await sandbox.BuildAsync(cancellationToken).ConfigureAwait(false);
            if (build.Succeeded)
            {
                return TestFileEditor.TestMethods(source).Count == 0 && parked.Count == 0
                    ? (source, parked, null) // everything was dropped or quarantined: nothing left to run
                    : (source, parked, null);
            }

            var errors = build.Errors
                .Where(e => e.File is not null && string.Equals(Path.GetFileName(e.File), FileName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (errors.Count == 0)
            {
                return (null, parked, "The build failed outside the generated file:\n" + GenerationPipeline.Summarize(build));
            }

            var located = TestFileEditor.Locate(source, errors.Select(e => (e.Line, e.Column)));
            if (located.HasUnfixableErrors || (located.Methods.Count == 0 && located.UsingLines.Count == 0))
            {
                return (null, parked, $"The test file does not compile outside any test: {errors[0].Code}: {errors[0].Message}");
            }

            foreach (var method in located.Methods)
            {
                var own = errors.Where(e => TestFileEditor.Locate(source, [(e.Line, e.Column)]).Methods.Contains(method));
                parked[method] = (FixApplier.MethodSource(source, method) ?? string.Empty, string.Join('\n', own.Select(e => $"{e.Code}: {e.Message}")));
            }

            source = TestFileEditor.RemoveUsingsOnLines(source, located.UsingLines.ToList());
            source = TestFileEditor.RemoveMethods(source, located.Methods.ToList());
            if (TestFileEditor.TestMethods(source).Count == 0)
            {
                // Everything is parked: nothing to build or run, but the LLM can still fix them.
                return (source, parked, null);
            }
        }

        return (null, parked, "The test file still does not compile after setting aside the broken tests.");
    }

    /// <summary>
    /// Reruns the passing tests in new processes: once under the same culture (non-determinism such as
    /// <c>string.GetHashCode</c>), and once under a culture that formats numbers differently.
    /// </summary>
    private async Task<string> QuarantineAsync(string source, CancellationToken cancellationToken)
    {
        if (TestFileEditor.TestMethods(source).Count == 0)
        {
            return source;
        }

        var alternative = TestCultures.AlternativeTo(s_primaryCulture);
        for (var run = 1; run < request.Runs; run++)
        {
            var culture = run == request.Runs - 1 && request.Runs > 2 ? alternative : s_primaryCulture;
            var result = await sandbox.RunTestsAsync(QualifiedClassName, cancellationToken, culture).ConfigureAwait(false);
            foreach (var failure in result.Results.Where(r => r.Outcome != TestOutcome.Passed))
            {
                var reason = culture.Equals(s_primaryCulture)
                    ? $"non-deterministic: passed, then failed on rerun {run}: {FirstLines(failure.FailureMessage, 3)}"
                    : $"depends on the current culture: passes under {TestCultures.Describe(s_primaryCulture)}, fails under {TestCultures.Describe(culture)}: {FirstLines(failure.FailureMessage, 3)}";
                _quarantined.Add(new RejectedTest(failure.Method, reason, RejectionKind.Quarantined));
                source = TestFileEditor.RemoveMethods(source, [failure.Method]);
            }
        }

        return source;
    }

    private async Task<(LlmReply? Reply, string? Error)> AskAsync(CancellationToken cancellationToken)
    {
        try
        {
            var reply = await TestGenerator.AskAsync(chat, _conversation, request.Llm, cancellationToken).ConfigureAwait(false);
            _inputTokens += reply.InputTokens;
            _outputTokens += reply.OutputTokens;
            budget.Spend(reply);
            _conversation.Add(new ChatMessage(ChatRole.Assistant, reply.Text));
            return (reply, null);
        }
        catch (AmberGenerationException ex)
        {
            // One failed call (rate limit, missing recording...) costs this batch, not the tests other batches produced.
            return (null, ex.Message);
        }
    }

    /// <summary>What happened to a test across fix rounds (no code in the reply, guard refusals...), kept for the report.</summary>
    private void Note(string method, string note)
    {
        if (!_notes.TryGetValue(method, out var notes))
        {
            _notes[method] = notes = [];
        }

        notes.Add(note);
    }

    private string Notes(string method) =>
        _notes.TryGetValue(method, out var notes) ? $" ({string.Join("; ", notes)})" : string.Empty;

    private string RejectTrivial(string source)
    {
        foreach (var trivial in TrivialityGate.Find(source))
        {
            source = Drop(source, trivial.Name, $"trivial ({trivial.Rule}): {trivial.Reason}", RejectionKind.Trivial);
        }

        return source;
    }

    private string Drop(string source, string method, string reason, RejectionKind kind = RejectionKind.DidNotConverge)
    {
        _rejected.Add(new RejectedTest(method, reason, kind));
        return TestFileEditor.RemoveMethods(source, [method]);
    }

    private BatchOutcome Fail(string problem)
    {
        progress?.Report($"  Batch {number} produced no tests: {problem}");
        return new BatchOutcome(
            number, methods, _generated, 0, [], _fixRounds, _fixedWithoutLlm, 0, _guardRejections,
            _rejected, _quarantined, problem, _inputTokens, _outputTokens);
    }

    private static string FirstLines(string? text, int count) =>
        text is null ? "(no message)" : string.Join(" | ", text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(count).Select(l => l.Trim()));
}
