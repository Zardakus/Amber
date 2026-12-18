using Microsoft.Extensions.AI;

namespace Amber.E2E.Tests;

internal static class Repository
{
    public static string Root { get; } = FindRoot();

    public static string LegacyPayroll => Path.Combine(Root, "samples", "LegacyPayroll", "LegacyPayroll.csproj");

    public static string LegacyPayrollVB => Path.Combine(Root, "samples", "LegacyPayrollVB", "LegacyPayrollVB.vbproj");

    public static string Recordings => Path.Combine(Root, "tests", "recordings");

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Amber.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not find the repository root (Amber.slnx).");
    }
}

/// <summary>
/// A fake model that answers with hand-written replies, in order (the last one repeats). Used to drive each
/// branch of the pipeline on purpose. It records what it was sent.
/// </summary>
internal sealed class ScriptedChatClient(params string[] replies) : IChatClient
{
    /// <summary>A reply the fake model refuses, the way adapters report a refusal or a content filter.</summary>
    public const string Refusal = "<refusal>";

    public int Calls { get; private set; }

    public List<IReadOnlyList<ChatMessage>> Requests { get; } = [];

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Requests.Add(messages.ToList());
        var reply = replies[Math.Min(Calls, replies.Length - 1)];
        Calls++;
        var refused = reply == Refusal;
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, refused ? string.Empty : reply))
        {
            Usage = new UsageDetails { InputTokenCount = 1000, OutputTokenCount = 500 },
            FinishReason = refused ? ChatFinishReason.ContentFilter : ChatFinishReason.Stop,
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}

/// <summary>A temporary output directory per test.</summary>
internal sealed class TempDirectory : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "amber-e2e", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
