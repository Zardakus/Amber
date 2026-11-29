using Microsoft.Extensions.AI;

namespace Amber.Generation;

/// <summary>Which model to call and how. Everything here is part of a recording's fingerprint.</summary>
/// <param name="Provider">One of <see cref="LlmProviders.Names"/>; <c>gemini</c> by default (free tier).</param>
/// <param name="Model">The model id, for example <c>gemini-4-hydrogen</c>.</param>
/// <param name="MaxOutputTokens">Cap on the reply length. A test file for a few methods fits comfortably.</param>
/// <param name="Effort">
/// How much the model reasons before answering. Null leaves it to the provider's default, which is the only safe
/// choice for models that don't support the setting.
/// </param>
/// <param name="BaseUrl">Overrides the provider's endpoint (for example a remote Ollama).</param>
public sealed record LlmSettings(
    string Provider = LlmProviders.Gemini,
    string Model = LlmProviders.GeminiDefaultModel,
    int MaxOutputTokens = 16_000,
    ReasoningEffort? Effort = null,
    string? BaseUrl = null)
{
    internal ChatOptions ToChatOptions() => new()
    {
        ModelId = Model,
        MaxOutputTokens = MaxOutputTokens,
        Reasoning = Effort is { } effort ? new ReasoningOptions { Effort = effort } : null,
    };
}

/// <summary>How the LLM is reached: for real, for real while saving replies, or only from saved replies.</summary>
public enum LlmMode
{
    Live,
    Record,
    Replay,
}
