using System.Text.Json;
using System.Text.Json.Serialization;
using Amber.Analysis;

namespace Amber.Cli.Output;

internal static class JsonAnalysisWriter
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Write(ClassAnalysis analysis) => JsonSerializer.Serialize(analysis, s_options) + "\n";
}
