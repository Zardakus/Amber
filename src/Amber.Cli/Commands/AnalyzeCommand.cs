using System.CommandLine;
using Amber.Analysis;
using Amber.Cli.Output;

namespace Amber.Cli.Commands;

/// <summary><c>amber analyze</c>: classify a class's (or module's) methods and show the prompt context, without calling an LLM.</summary>
internal static class AnalyzeCommand
{
    public static Command Create()
    {
        var project = new Option<FileInfo>("--project", "-p")
        {
            Description = "Path to the target .csproj or .vbproj (SDK-style, .NET 8 or later).",
            Required = true,
        };
        var className = new Option<string>("--class", "-c")
        {
            Description = "Full name of the class or Visual Basic module to analyze, for example MyApp.Billing.InvoiceCalculator. In Visual Basic, include the root namespace.",
            Required = true,
        };
        var method = new Option<string?>("--method", "-m")
        {
            Description = "Only analyze the public methods with this name.",
        };
        var rules = new Option<FileInfo?>("--rules")
        {
            Description = "JSON file with dependency rules that replaces the built-in list.",
        };
        var format = new Option<OutputFormat>("--format")
        {
            Description = "Output format.",
            DefaultValueFactory = _ => OutputFormat.Text,
        };
        var showContext = new Option<bool>("--context")
        {
            Description = "Also print the prompt context (class skeleton and referenced types). Always included in JSON.",
        };

        var command = new Command("analyze", "Classify the methods of a class and build the prompt context. Does not call an LLM.")
        {
            project,
            className,
            method,
            rules,
            format,
            showContext,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var request = new AnalyzeRequest(
                parseResult.GetValue(project)!.FullName,
                parseResult.GetValue(className)!,
                parseResult.GetValue(method),
                parseResult.GetValue(rules)?.FullName);

            try
            {
                var analysis = await ProjectAnalysis.AnalyzeAsync(request, cancellationToken).ConfigureAwait(false);
                var output = parseResult.GetValue(format) == OutputFormat.Json
                    ? JsonAnalysisWriter.Write(analysis)
                    : TextAnalysisWriter.Write(analysis, Environment.CurrentDirectory, parseResult.GetValue(showContext));
                await Console.Out.WriteAsync(output).ConfigureAwait(false);
                return ExitCodes.Success;
            }
            catch (AmberAnalysisException ex)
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
}

internal enum OutputFormat
{
    Text,
    Json,
}
