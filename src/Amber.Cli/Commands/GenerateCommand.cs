using System.CommandLine;
using Amber.Analysis;
using Amber.Cli.Output;
using Amber.Core;
using Amber.Generation;
using Amber.Generation.Recording;
using Amber.Reporting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace Amber.Cli.Commands;

/// <summary><c>amber generate</c>: generate characterization tests for a class and keep the ones that compile and pass.</summary>
internal static class GenerateCommand
{
    private const string RecordingsVariable = "AMBER_RECORDINGS_DIR";

    public static Command Create()
    {
        var project = new Option<FileInfo>("--project", "-p")
        {
            Description = "Path to the target .csproj (SDK-style, .NET 8 or later).",
            Required = true,
        };
        var className = new Option<string>("--class", "-c")
        {
            Description = "Full name of the class to test, for example MyApp.Billing.InvoiceCalculator.",
            Required = true,
        };
        var method = new Option<string?>("--method", "-m")
        {
            Description = "Only generate tests for the public methods with this name.",
        };
        var output = new Option<DirectoryInfo>("--output", "-o")
        {
            Description = "Directory for the generated test file.",
            DefaultValueFactory = _ => new DirectoryInfo("amber-output"),
        };
        var provider = new Option<string>("--provider")
        {
            Description = $"LLM provider: {string.Join(", ", LlmProviders.Names)}. Gemini's free tier is the default.",
            DefaultValueFactory = _ => LlmProviders.Gemini,
        };
        provider.AcceptOnlyFromAmong([.. LlmProviders.Names]);
        var model = new Option<string?>("--model")
        {
            Description = $"Model id (default for gemini: {LlmProviders.GeminiDefaultModel}; required for ollama).",
        };
        var effort = new Option<ReasoningEffort?>("--effort")
        {
            Description = "How much the model reasons before answering (Low, Medium, High, ExtraHigh). Default: the provider's own.",
        };
        var baseUrl = new Option<string?>("--base-url")
        {
            Description = "Override the provider's OpenAI-compatible endpoint (for example a remote Ollama).",
        };
        var batchSize = new Option<int>("--batch-size")
        {
            Description = "Methods per prompt.",
            DefaultValueFactory = _ => 3,
        };
        var rules = new Option<FileInfo?>("--rules")
        {
            Description = "JSON file with dependency rules that replaces the built-in list.",
        };
        var keepSandbox = new Option<bool>("--keep-sandbox")
        {
            Description = "Keep the temporary sandbox project on disk for inspection.",
        };
        var maxFixRounds = new Option<int>("--max-fix-rounds")
        {
            Description = "LLM fix requests per batch. Assertions fixed from the observed value don't count.",
            DefaultValueFactory = _ => 3,
        };
        var maxTokens = new Option<long>("--max-tokens")
        {
            Description = "Token budget for the run (input + output). When reached, no new batch or fix starts; what passed is still delivered.",
            DefaultValueFactory = _ => 200_000,
        };
        var runs = new Option<int>("--runs")
        {
            Description = "How many times a test must pass, in separate processes (the last under a different culture) before it is delivered.",
            DefaultValueFactory = _ => 3,
        };
        var noCoverage = new Option<bool>("--no-coverage")
        {
            Description = "Skip measuring the delivered tests' coverage with coverlet (installed on first use).",
        };

        var command = new Command("generate", "Generate characterization tests for a class with an LLM. Only tests that compile and pass are delivered.")
        {
            project, className, method, output, provider, model, effort, baseUrl, batchSize, maxFixRounds, maxTokens, runs, noCoverage, rules, keepSandbox,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            try
            {
                var settings = LlmProviders.Settings(
                    parseResult.GetValue(provider)!,
                    parseResult.GetValue(model),
                    parseResult.GetValue(effort),
                    parseResult.GetValue(baseUrl));
                var request = new GenerateRequest(
                    parseResult.GetValue(project)!.FullName,
                    parseResult.GetValue(className)!,
                    parseResult.GetValue(output)!.FullName,
                    settings,
                    parseResult.GetValue(method),
                    parseResult.GetValue(batchSize),
                    parseResult.GetValue(rules)?.FullName,
                    parseResult.GetValue(keepSandbox),
                    Math.Max(0, parseResult.GetValue(maxFixRounds)),
                    Math.Max(1, parseResult.GetValue(maxTokens)),
                    Math.Max(1, parseResult.GetValue(runs)),
                    Coverage: !parseResult.GetValue(noCoverage));

                var (mode, recordings) = ReadLlmMode();
                using var chat = ChatClientFactory.Create(settings, mode, recordings, Secrets());
                if (mode != LlmMode.Live)
                {
                    await Console.Error.WriteLineAsync($"LLM mode: {mode.ToString().ToLowerInvariant()} ({recordings})").ConfigureAwait(false);
                }

                var result = await new GenerationPipeline(chat, new SynchronousProgress(Console.Error)).RunAsync(request, cancellationToken).ConfigureAwait(false);
                var report = RunReport.From(request, result, DateTimeOffset.UtcNow);
                var (markdown, json) = await ReportFiles.WriteAsync(report, request.OutputDirectory, cancellationToken).ConfigureAwait(false);
                await Console.Out.WriteAsync(TextGenerateWriter.Write(result, Environment.CurrentDirectory, [markdown, json])).ConfigureAwait(false);
                return result.OutputFile is null ? ExitCodes.NoTestsDelivered : ExitCodes.Success;
            }
            catch (Exception ex) when (ex is AmberAnalysisException or AmberGenerationException or AmberVerificationException)
            {
                await Console.Error.WriteLineAsync($"error: {ex.Message}").ConfigureAwait(false);
                return ExitCodes.PreconditionFailed;
            }
            catch (OperationCanceledException)
            {
                return ExitCodes.Cancelled;
            }
        });

        return command;
    }

    /// <summary>Secrets come from environment variables first, then from user-secrets (id <c>amber-cli</c>).</summary>
    private static Func<string, string?> Secrets()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets(ChatClientFactory.UserSecretsId)
            .AddEnvironmentVariables()
            .Build();
        return key => configuration[key];
    }

    private static (LlmMode Mode, string Recordings) ReadLlmMode()
    {
        var raw = Environment.GetEnvironmentVariable(ReplayChatClient.ModeVariable);
        var mode = raw?.ToLowerInvariant() switch
        {
            null or "" or "live" => LlmMode.Live,
            "record" => LlmMode.Record,
            "replay" => LlmMode.Replay,
            _ => throw new AmberGenerationException($"{ReplayChatClient.ModeVariable} must be live, record or replay (got '{raw}')."),
        };
        var recordings = Environment.GetEnvironmentVariable(RecordingsVariable) is { Length: > 0 } dir
            ? Path.GetFullPath(dir)
            : Path.GetFullPath("recordings");
        return (mode, recordings);
    }

    /// <summary>Writes progress immediately and in order (unlike <see cref="Progress{T}"/>, which posts to the thread pool).</summary>
    private sealed class SynchronousProgress(TextWriter writer) : IProgress<string>
    {
        public void Report(string value) => writer.WriteLine(value);
    }
}
