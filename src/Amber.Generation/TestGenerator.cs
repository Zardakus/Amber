using Microsoft.Extensions.AI;

namespace Amber.Generation;

/// <summary>What the model replied, and what it cost in tokens.</summary>
public sealed record LlmReply(string Text, long InputTokens, long OutputTokens, string? FinishReason)
{
    /// <summary>A refusal or content filter, which adapters map to <see cref="ChatFinishReason.ContentFilter"/>.</summary>
    public bool WasRefused => FinishReason == ChatFinishReason.ContentFilter.Value;

    /// <summary>The reply hit <see cref="LlmSettings.MaxOutputTokens"/> and is probably cut off.</summary>
    public bool WasTruncated => FinishReason == ChatFinishReason.Length.Value;
}

/// <summary>Sends one batch prompt and returns the reply. Retries are the SDK's job; failed batches are the pipeline's.</summary>
public static class TestGenerator
{
    /// <exception cref="AmberGenerationException">The call failed (network, authentication, rate limit after retries...).</exception>
    public static async Task<LlmReply> AskAsync(
        IChatClient client, IReadOnlyList<ChatMessage> messages, LlmSettings settings, CancellationToken cancellationToken)
    {
        ChatResponse response;
        try
        {
            response = await client.GetResponseAsync(messages, settings.ToChatOptions(), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The SDK's own timeout surfaces as a cancellation; only the user's Ctrl+C should cancel the run.
            throw new AmberGenerationException($"The call to {settings.Provider} ({settings.Model}) timed out.", ex);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or AmberGenerationException))
        {
            throw new AmberGenerationException($"The call to {settings.Provider} ({settings.Model}) failed: {ex.Message}", ex);
        }

        return new LlmReply(
            response.Text,
            response.Usage?.InputTokenCount ?? 0,
            response.Usage?.OutputTokenCount ?? 0,
            response.FinishReason?.Value);
    }
}
