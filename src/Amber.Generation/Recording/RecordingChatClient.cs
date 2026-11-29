using Microsoft.Extensions.AI;

namespace Amber.Generation.Recording;

/// <summary>Calls the real model and saves each request and reply, so the run can be replayed later.</summary>
public sealed class RecordingChatClient(IChatClient inner, LlmSettings settings, string recordingsDirectory)
    : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        var response = await base.GetResponseAsync(list, options, cancellationToken).ConfigureAwait(false);

        new Recording(
            RequestFingerprint.Compute(settings, list),
            settings.Provider,
            settings.Model,
            settings.MaxOutputTokens,
            settings.Effort?.ToString() ?? "default",
            RequestFingerprint.Summarize(list),
            list.Select(m => new RecordedMessage(m.Role.Value, RequestFingerprint.Normalize(m.Text))).ToList(),
            new RecordedReply(
                RequestFingerprint.Normalize(response.Text),
                response.Usage?.InputTokenCount ?? 0,
                response.Usage?.OutputTokenCount ?? 0,
                response.FinishReason?.Value))
            .Save(recordingsDirectory);

        return response;
    }
}
