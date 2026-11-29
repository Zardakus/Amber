using System.CommandLine;
using Amber.Cli.Commands;

var root = new RootCommand("Amber: generates characterization tests for legacy C# code with an LLM.")
{
    AnalyzeCommand.Create(),
    GenerateCommand.Create(),
};

return await root.Parse(args).InvokeAsync().ConfigureAwait(false);
