using Amber.Analysis;
using Amber.Generation;
using Amber.Verification;
using Microsoft.Extensions.AI;

namespace Amber.Core;

/// <summary>One batch: prompt, reply, compile (pruning what doesn't compile), run, keep what passes.</summary>
internal sealed class BatchRun(
    int number,
    int total,
    IReadOnlyList<string> methods,
    AnalyzedClass target,
    Sandbox sandbox,
    LlmSettings llm,
    IChatClient chat,
    IProgress<string>? progress)
{
    /// <summary>Rounds of "remove the tests that don't compile, build again" per batch.</summary>
    private const int MaxPruneRounds = 5;

    private readonly List<RejectedTest> _rejected = [];
    private long _inputTokens;
    private long _outputTokens;
    private int _generated;
    private int _compiled;

    public string FileName { get; } = $"Batch{number:00}.cs";

    private string ClassName => $"{PromptBuilder.TestClassName(target)}_Batch{number:00}";

    private string QualifiedClassName => $"{PromptBuilder.TestNamespace(target)}.{ClassName}";

    public async Task<BatchOutcome> RunAsync(CancellationToken cancellationToken)
    {
        progress?.Report($"Batch {number}/{total}: {string.Join(", ", methods)}. Asking {llm.Model}...");

        var messages = PromptBuilder.Build(target, target.BuildContext(methods.ToList()));
        LlmReply reply;
        try
        {
            reply = await TestGenerator.AskAsync(chat, messages, llm, cancellationToken).ConfigureAwait(false);
        }
        catch (AmberGenerationException ex)
        {
            // One failed call (rate limit, missing recording...) costs this batch, not the tests other batches produced.
            return Fail(ex.Message);
        }

        _inputTokens = reply.InputTokens;
        _outputTokens = reply.OutputTokens;

        if (reply.WasRefused)
        {
            return Fail("The model refused the request.");
        }

        if (GeneratedTestFile.TryParse(reply.Text, out var problem) is not { } file)
        {
            return Fail(reply.WasTruncated ? $"The reply was cut off at {llm.MaxOutputTokens} output tokens. {problem}" : problem!);
        }

        _generated = file.TestMethods.Count;
        var source = TestFileEditor.RenameClass(file.Source, ClassName);

        var compiled = await CompileAsync(source, cancellationToken).ConfigureAwait(false);
        if (compiled is null)
        {
            return Fail(_rejected.Count > 0 ? "None of the generated tests compiled." : "The test file does not compile.", keepRejected: true);
        }

        source = compiled;
        _compiled = TestFileEditor.TestMethods(source).Count;
        progress?.Report($"  {_generated} tests generated, {_compiled} compiled. Running...");

        var run = await sandbox.RunTestsAsync(QualifiedClassName, cancellationToken).ConfigureAwait(false);
        if (run.Problem is not null)
        {
            return Fail(run.Problem, keepRejected: true);
        }

        var passed = run.Results.Where(r => r.Outcome == TestOutcome.Passed).Select(r => r.Method).ToHashSet(StringComparer.Ordinal);
        foreach (var result in run.Results.Where(r => r.Outcome != TestOutcome.Passed))
        {
            _rejected.Add(new RejectedTest(result.Method, result.Outcome == TestOutcome.Failed
                ? $"failed: {FirstLines(result.FailureMessage, 3)}"
                : result.Outcome.ToString().ToLowerInvariant()));
        }

        foreach (var missing in TestFileEditor.TestMethods(source).Where(m => !passed.Contains(m) && run.Results.All(r => r.Method != m)))
        {
            _rejected.Add(new RejectedTest(missing, "did not run"));
        }

        if (passed.Count == 0)
        {
            sandbox.DeleteTestFile(FileName);
        }
        else
        {
            sandbox.WriteTestFile(FileName, TestFileEditor.KeepOnly(source, passed));
        }

        progress?.Report($"  {passed.Count} passed.");
        return new BatchOutcome(number, methods, _generated, _compiled, passed.Count, _rejected, null, _inputTokens, _outputTokens);
    }

    /// <summary>Builds the batch file, removing tests (and unresolved usings) that have compiler errors, until it builds.</summary>
    private async Task<string?> CompileAsync(string source, CancellationToken cancellationToken)
    {
        for (var round = 0; round < MaxPruneRounds; round++)
        {
            sandbox.WriteTestFile(FileName, source);
            var build = await sandbox.BuildAsync(cancellationToken).ConfigureAwait(false);
            if (build.Succeeded)
            {
                return source;
            }

            var errors = build.Errors
                .Where(e => e.File is not null && string.Equals(Path.GetFileName(e.File), FileName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (errors.Count == 0)
            {
                sandbox.DeleteTestFile(FileName);
                _rejected.Add(new RejectedTest("(batch)", "build failed outside the generated file:\n" + GenerationPipeline.Summarize(build)));
                return null;
            }

            var located = TestFileEditor.Locate(source, errors.Select(e => (e.Line, e.Column)));
            if (located.HasUnfixableErrors || (located.Methods.Count == 0 && located.UsingLines.Count == 0))
            {
                sandbox.DeleteTestFile(FileName);
                _rejected.Add(new RejectedTest("(file)", $"does not compile: {errors[0].Code}: {errors[0].Message}"));
                return null;
            }

            foreach (var method in located.Methods)
            {
                var first = errors.First(e => TestFileEditor.Locate(source, [(e.Line, e.Column)]).Methods.Contains(method));
                _rejected.Add(new RejectedTest(method, $"does not compile: {first.Code}: {first.Message}"));
            }

            source = TestFileEditor.RemoveUsingsOnLines(source, located.UsingLines.ToList());
            source = TestFileEditor.RemoveMethods(source, located.Methods.ToList());
            if (TestFileEditor.TestMethods(source).Count == 0)
            {
                sandbox.DeleteTestFile(FileName);
                return null;
            }
        }

        sandbox.DeleteTestFile(FileName);
        return null;
    }

    private BatchOutcome Fail(string problem, bool keepRejected = false)
    {
        progress?.Report($"  Batch {number} produced no tests: {problem}");
        return new BatchOutcome(number, methods, _generated, _compiled, 0, keepRejected ? _rejected : [], problem, _inputTokens, _outputTokens);
    }

    private static string FirstLines(string? text, int count) =>
        text is null ? "(no message)" : string.Join(" | ", text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(count).Select(l => l.Trim()));
}
