using Amber.Analysis;
using Amber.Generation;
using Amber.Verification;
using Microsoft.Extensions.AI;

namespace Amber.Core;

/// <summary>
/// The M1 pipeline: analyze, then for each batch of testable methods ask the LLM for tests, compile them in the
/// sandbox (dropping tests that don't compile), run them and keep only the ones that pass. There is no fix loop yet:
/// a failing test is discarded, not corrected.
/// </summary>
public sealed class GenerationPipeline(IChatClient chat, IProgress<string>? progress = null)
{
    public async Task<GenerateResult> RunAsync(GenerateRequest request, CancellationToken cancellationToken = default)
    {
        var (project, target) = await ProjectAnalysis.LoadAndAnalyzeAsync(
            new AnalyzeRequest(request.ProjectPath, request.ClassName, request.MethodName, request.RulesPath),
            cancellationToken).ConfigureAwait(false);

        var testable = target.TestableMethodNames;
        if (testable.Count == 0)
        {
            return new GenerateResult(target.Result, [], null, 0, "No testable methods: see the classification above.", null);
        }

        var batches = testable.Chunk(Math.Max(1, request.BatchSize)).ToList();
        using var sandbox = Sandbox.Create(project.ProjectPath, project.TargetFramework, request.KeepSandbox);

        Report($"Preparing the sandbox (restore and build of {Path.GetFileName(project.ProjectPath)})...");
        var warmUp = await sandbox.BuildAsync(cancellationToken).ConfigureAwait(false);
        if (!warmUp.Succeeded)
        {
            throw new AmberVerificationException("The sandbox test project does not build:\n" + Summarize(warmUp));
        }

        var outcomes = new List<BatchOutcome>();
        var kept = new List<string>();
        for (var i = 0; i < batches.Count; i++)
        {
            var batch = new BatchRun(i + 1, batches.Count, batches[i], target, sandbox, request.Llm, chat, progress);
            var outcome = await batch.RunAsync(cancellationToken).ConfigureAwait(false);
            outcomes.Add(outcome);
            if (outcome.Passed > 0)
            {
                kept.Add(batch.FileName);
            }
        }

        var (outputFile, accepted, problem) = await DeliverAsync(target, sandbox, kept, request.OutputDirectory, cancellationToken).ConfigureAwait(false);
        return new GenerateResult(target.Result, outcomes, outputFile, accepted, problem, request.KeepSandbox ? sandbox.Directory : null);
    }

    /// <summary>Merges the passing tests of every batch into one file, verifies it once more, and writes it to the output.</summary>
    private async Task<(string? File, int Accepted, string? Problem)> DeliverAsync(
        AnalyzedClass target, Sandbox sandbox, IReadOnlyList<string> batchFiles, string outputDirectory, CancellationToken cancellationToken)
    {
        if (batchFiles.Count == 0)
        {
            return (null, 0, "No generated test passed.");
        }

        var testNamespace = PromptBuilder.TestNamespace(target);
        var testClass = PromptBuilder.TestClassName(target);
        var merged = TestFileEditor.Merge(batchFiles.Select(sandbox.ReadTestFile), testNamespace, testClass);
        foreach (var file in batchFiles)
        {
            sandbox.DeleteTestFile(file);
        }

        var finalName = $"{testClass}.cs";
        sandbox.WriteTestFile(finalName, merged);

        Report("Verifying the merged test file...");
        var build = await sandbox.BuildAsync(cancellationToken).ConfigureAwait(false);
        if (!build.Succeeded)
        {
            return (null, 0, "The merged test file does not compile:\n" + Summarize(build));
        }

        var run = await sandbox.RunTestsAsync($"{testNamespace}.{testClass}", cancellationToken).ConfigureAwait(false);
        var failing = run.Results.Where(r => r.Outcome != TestOutcome.Passed).Select(r => r.Method).ToList();
        if (run.Problem is not null || failing.Count > 0 || run.Results.Count == 0)
        {
            var reason = run.Problem ?? $"tests that passed alone failed together: {string.Join(", ", failing)}";
            return (null, 0, $"The merged test file did not pass verification ({reason}).");
        }

        Directory.CreateDirectory(outputDirectory);
        var outputFile = Path.GetFullPath(Path.Combine(outputDirectory, finalName));
        await File.WriteAllTextAsync(outputFile, merged, cancellationToken).ConfigureAwait(false);
        return (outputFile, run.Results.Count, null);
    }

    private void Report(string message) => progress?.Report(message);

    internal static string Summarize(BuildResult build) =>
        build.Errors.Count > 0
            ? string.Join('\n', build.Errors.Take(10).Select(e => $"  {e.Code}: {e.Message}" + (e.File is null ? string.Empty : $" ({Path.GetFileName(e.File)}:{e.Line})")))
            : "  " + build.RawOutput.Trim().Split('\n').TakeLast(10).Aggregate((a, b) => a + "\n  " + b);
}
