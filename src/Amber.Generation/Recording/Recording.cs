using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;

namespace Amber.Generation.Recording;

public sealed record RecordedMessage(string Role, string Text);

public sealed record RecordedReply(string Text, long InputTokens, long OutputTokens, string? FinishReason);

/// <summary>
/// One saved request and its reply. The request is stored in full so a reviewer can diff
/// what changed when a prompt edit forces a re-recording.
/// </summary>
public sealed record Recording(
    string Fingerprint,
    string Provider,
    string Model,
    int MaxOutputTokens,
    string Effort,
    string Summary,
    IReadOnlyList<RecordedMessage> Request,
    RecordedReply Reply)
{
    private static readonly JsonSerializerOptions s_json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string FileName(string fingerprint) => $"{fingerprint}.json";

    public static Recording? TryLoad(string directory, string fingerprint)
    {
        var path = Path.Combine(directory, FileName(fingerprint));
        return File.Exists(path) ? JsonSerializer.Deserialize<Recording>(File.ReadAllText(path), s_json) : null;
    }

    public void Save(string directory)
    {
        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(this, s_json).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        File.WriteAllText(Path.Combine(directory, FileName(Fingerprint)), json);
    }
}

/// <summary>
/// Identifies a request by what determines the reply: the model settings and the exact message text.
/// Any prompt change produces a new fingerprint, on purpose: a new prompt needs a new reply.
/// </summary>
public static class RequestFingerprint
{
    public static string Compute(LlmSettings settings, IEnumerable<ChatMessage> messages)
    {
        var canonical = new StringBuilder()
            .Append("provider=").Append(settings.Provider).Append('\n')
            .Append("model=").Append(settings.Model).Append('\n')
            .Append("maxOutputTokens=").Append(settings.MaxOutputTokens).Append('\n')
            .Append("effort=").Append(settings.Effort?.ToString() ?? "default").Append('\n');
        foreach (var message in messages)
        {
            canonical.Append("--- ").Append(message.Role.Value).Append('\n').Append(Normalize(message.Text)).Append('\n');
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));
        return Convert.ToHexStringLower(hash)[..16];
    }

    internal static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The first line of the last user message: enough to tell which batch a recording belongs to.</summary>
    public static string Summarize(IEnumerable<ChatMessage> messages)
    {
        var user = messages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var firstLine = Normalize(user).Split('\n', 2)[0];
        return firstLine.Length <= 200 ? firstLine : firstLine[..200] + "...";
    }
}
