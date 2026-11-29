using Microsoft.Extensions.AI;

namespace Amber.Generation.Recording;

/// <summary>
/// Answers from saved recordings only, so the end-to-end pipeline runs in CI without an API key or cost.
/// A request without a recording fails with the command to create one.
/// </summary>
public sealed class ReplayChatClient(LlmSettings settings, string recordingsDirectory) : IChatClient
{
    public const string ModeVariable = "AMBER_LLM_MODE";

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        var fingerprint = RequestFingerprint.Compute(settings, list);
        var recording = Recording.TryLoad(recordingsDirectory, fingerprint)
            ?? throw new AmberGenerationException(
                $"No recording for this request (fingerprint {fingerprint}) in '{recordingsDirectory}'.\n" +
                $"  Batch: {RequestFingerprint.Summarize(list)}\n" +
                $"  The prompt or model settings changed since it was recorded. Re-record with {ModeVariable}=record " +
                $"(calls the real API and costs tokens).");

        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, recording.Reply.Text))
        {
            ModelId = recording.Model,
            FinishReason = recording.Reply.FinishReason is { } reason ? new ChatFinishReason(reason) : null,
            Usage = new UsageDetails
            {
                InputTokenCount = recording.Reply.InputTokens,
                OutputTokenCount = recording.Reply.OutputTokens,
            },
        };
        return Task.FromResult(response);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Amber does not stream responses.");

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }
}
