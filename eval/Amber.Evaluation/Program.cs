using System.Diagnostics;
using Amber.Analysis;
using Amber.Core;
using Amber.Generation;
using Amber.Reporting;

// Runs the generate pipeline on every class of the samples/LegacyPayroll catalog, like `amber generate` would,
// and writes evaluation.md / evaluation.json (the README's metrics table) next to each class's tests and reports.
//
//   dotnet run --project eval/Amber.Evaluation -c Release -- [--output eval-results] [--model <id>] [--no-mutation] [--class <Full.Name>]...
//
// The model is reached like the CLI reaches it: AMBER_LLM_MODE (live, record, replay), AMBER_RECORDINGS_DIR, and
// GEMINI_API_KEY from the environment or user-secrets. With AMBER_LLM_MODE=replay and AMBER_RECORDINGS_DIR=tests/recordings,
// it replays the recorded Gemini run at no cost.
string[] catalog =
[
    "LegacyPayroll.Calculos.CalculadoraInss",
    "LegacyPayroll.Calculos.CalculadoraIrrf",
    "LegacyPayroll.Ferias.ServicoFerias",
    "LegacyPayroll.Validacao.ValidadorCpf",
    "LegacyPayroll.Cadastro.GeradorMatricula",
    "LegacyPayroll.Exportacao.ExportadorFolha",
    "LegacyPayroll.Ponto.ControlePonto",
];

var output = "eval-results";
string? model = null;
var mutation = true;
var classes = new List<string>();
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--output" when i + 1 < args.Length:
            output = args[++i];
            break;
        case "--model" when i + 1 < args.Length:
            model = args[++i];
            break;
        case "--class" when i + 1 < args.Length:
            classes.Add(args[++i]);
            break;
        case "--no-mutation":
            mutation = false;
            break;
        default:
            await Console.Error.WriteLineAsync($"Unknown argument '{args[i]}'. Options: --output <dir>, --model <id>, --class <Full.Name>, --no-mutation.");
            return 2;
    }
}

var root = FindRepositoryRoot();
var project = Path.Combine(root, "samples", "LegacyPayroll", "LegacyPayroll.csproj");
output = Path.GetFullPath(output);
var settings = LlmProviders.Settings(LlmProviders.Gemini, model);

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

var (client, mode, recordings) = ChatClientFactory.CreateFromEnvironment(settings);
using var chat = client;
await Console.Error.WriteLineAsync($"Evaluating with {settings.Provider} / {settings.Model}, LLM mode {mode.ToString().ToLowerInvariant()} ({recordings}). Output: {output}");

var runs = new List<EvaluationRun>();
foreach (var className in classes.Count > 0 ? classes : [.. catalog])
{
    await Console.Error.WriteLineAsync($"\n== {className}");
    var request = new GenerateRequest(project, className, output, settings, Coverage: true, Mutation: mutation);
    var watch = Stopwatch.StartNew();
    try
    {
        var result = await new GenerationPipeline(chat, new IndentedProgress()).RunAsync(request, cancel.Token);
        var report = RunReport.From(request, result, DateTimeOffset.UtcNow);
        await ReportFiles.WriteAsync(report, output, cancel.Token);
        runs.Add(new EvaluationRun(className, report, watch.Elapsed));
    }
    catch (Exception ex) when (ex is AmberAnalysisException or AmberGenerationException or AmberVerificationException)
    {
        // One class failing (a rate limit, say) shouldn't lose the others' results.
        await Console.Error.WriteLineAsync($"   failed: {ex.Message}");
        runs.Add(new EvaluationRun(className, null, watch.Elapsed, ex.Message));
    }
}

var evaluation = EvaluationReport.From(runs, settings.Provider, settings.Model, mode.ToString().ToLowerInvariant(), DateTimeOffset.UtcNow);
var markdown = EvaluationMarkdownWriter.Write(evaluation);
Directory.CreateDirectory(output);
await File.WriteAllTextAsync(Path.Combine(output, "evaluation.md"), markdown);
await File.WriteAllTextAsync(Path.Combine(output, "evaluation.json"), JsonReportWriter.Write(evaluation));
Console.WriteLine(markdown);
return runs.All(r => r.Report is null) ? 1 : 0;

static string FindRepositoryRoot()
{
    for (var directory = new DirectoryInfo(Environment.CurrentDirectory); directory is not null; directory = directory.Parent)
    {
        if (File.Exists(Path.Combine(directory.FullName, "Amber.slnx")))
        {
            return directory.FullName;
        }
    }

    throw new InvalidOperationException("Run this from inside the Amber repository (Amber.slnx not found).");
}

/// <summary>Prints the pipeline's progress at once, indented under the class it belongs to.</summary>
internal sealed class IndentedProgress : IProgress<string>
{
    public void Report(string value) => Console.Error.WriteLine($"   {value}");
}
