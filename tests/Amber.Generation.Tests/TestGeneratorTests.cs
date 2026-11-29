using Microsoft.Extensions.AI;

namespace Amber.Generation.Tests;

public class TestGeneratorTests
{
    [Fact]
    public async Task AnSdkTimeout_IsAGenerationFailure_NotACancellation()
    {
        using var client = new ThrowingChatClient(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));

        var exception = await Assert.ThrowsAsync<AmberGenerationException>(() =>
            TestGenerator.AskAsync(client, [new ChatMessage(ChatRole.User, "x")], new LlmSettings(), TestContext.Current.CancellationToken));

        Assert.Contains("timed out", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheUsersCancellation_StillCancels()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var client = new ThrowingChatClient(new OperationCanceledException(cancelled.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TestGenerator.AskAsync(client, [new ChatMessage(ChatRole.User, "x")], new LlmSettings(), cancelled.Token));
    }

    [Fact]
    public async Task OtherErrors_SayWhichProviderFailed()
    {
        using var client = new ThrowingChatClient(new HttpRequestException("429 Too Many Requests"));

        var exception = await Assert.ThrowsAsync<AmberGenerationException>(() =>
            TestGenerator.AskAsync(client, [new ChatMessage(ChatRole.User, "x")], new LlmSettings(), TestContext.Current.CancellationToken));

        Assert.Contains("gemini (gemini-4-hydrogen) failed: 429", exception.Message, StringComparison.Ordinal);
    }

    private sealed class ThrowingChatClient(Exception exception) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromException<ChatResponse>(exception);

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
