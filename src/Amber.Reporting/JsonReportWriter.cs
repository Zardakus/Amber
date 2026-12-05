using System.Text.Json;
using System.Text.Json.Serialization;

namespace Amber.Reporting;

/// <summary>The machine-readable report: camelCase, enums as strings, nulls omitted.</summary>
public static class JsonReportWriter
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Write(RunReport report) => Serialize(report);

    public static string Write(EvaluationReport evaluation) => Serialize(evaluation);

    private static string Serialize<T>(T value) =>
        JsonSerializer.Serialize(value, s_options).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
}
