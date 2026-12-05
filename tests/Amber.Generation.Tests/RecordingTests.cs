using Amber.Generation.Recording;
using Microsoft.Extensions.AI;

namespace Amber.Generation.Tests;

public sealed class RecordingTests : IDisposable
{
    private static readonly LlmSettings s_settings = new();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "amber-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Fingerprint_IsStable_AndIgnoresLineEndings()
    {
        var unix = RequestFingerprint.Compute(s_settings, Messages("line 1\nline 2"));
        var windows = RequestFingerprint.Compute(s_settings, Messages("line 1\r\nline 2"));

        Assert.Equal(unix, windows);
        Assert.Equal(16, unix.Length);
    }

    [Fact]
    public void Fingerprint_ChangesWithThePromptAndTheModelSettings()
    {
        var original = RequestFingerprint.Compute(s_settings, Messages("prompt"));

        Assert.NotEqual(original, RequestFingerprint.Compute(s_settings, Messages("prompt!")));
        Assert.NotEqual(original, RequestFingerprint.Compute(s_settings with { Model = "other-model" }, Messages("prompt")));
        Assert.NotEqual(original, RequestFingerprint.Compute(s_settings with { Effort = ReasoningEffort.High }, Messages("prompt")));
    }

    [Fact]
    public async Task RecordThenReplay_ReturnsTheSameReplyWithoutCallingTheModel()
    {
        var model = new ScriptedChatClient("```csharp\nclass A {}\n```", inputTokens: 1200, outputTokens: 300);
        using var recorder = new RecordingChatClient(model, s_settings, _directory);
        await recorder.GetResponseAsync(Messages("Write characterization tests for X"), cancellationToken: TestContext.Current.CancellationToken);

        using var replay = new ReplayChatClient(s_settings, _directory);
        var replayed = await replay.GetResponseAsync(Messages("Write characterization tests for X"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, model.Calls);
        Assert.Equal("```csharp\nclass A {}\n```", replayed.Text);
        Assert.Equal(1200, replayed.Usage?.InputTokenCount);
        Assert.Equal(300, replayed.Usage?.OutputTokenCount);

        var saved = Assert.Single(Directory.GetFiles(_directory));
        Assert.Contains("\"summary\": \"Write characterization tests for X\"", await File.ReadAllTextAsync(saved, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Replay_WithoutARecording_ExplainsHowToRecord()
    {
        using var replay = new ReplayChatClient(s_settings, _directory);

        var exception = await Assert.ThrowsAsync<AmberGenerationException>(() =>
            replay.GetResponseAsync(Messages("Write characterization tests for Y\nmore"), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("Batch: Write characterization tests for Y", exception.Message, StringComparison.Ordinal);
        Assert.Contains("AMBER_LLM_MODE=record", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Factory_LiveWithoutAKey_FailsWithInstructions()
    {
        var exception = Assert.Throws<AmberGenerationException>(() =>
            ChatClientFactory.Create(s_settings, LlmMode.Live, _directory, _ => null));

        Assert.Contains("GEMINI_API_KEY is not set", exception.Message, StringComparison.Ordinal);
        Assert.Contains("dotnet user-secrets set", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Factory_ReplayNeedsNoKey()
    {
        using var client = ChatClientFactory.Create(s_settings, LlmMode.Replay, _directory, _ => null);

        Assert.IsType<ReplayChatClient>(client);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static List<ChatMessage> Messages(string user) =>
        [new ChatMessage(ChatRole.System, "system"), new ChatMessage(ChatRole.User, user)];

    private sealed class ScriptedChatClient(string reply, long inputTokens, long outputTokens) : IChatClient
    {
        public int Calls { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, reply))
            {
                Usage = new UsageDetails { InputTokenCount = inputTokens, OutputTokenCount = outputTokens },
                FinishReason = ChatFinishReason.Stop,
            });
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
