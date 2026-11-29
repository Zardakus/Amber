using Microsoft.Extensions.AI;

namespace Amber.Generation;

/// <param name="Name">The value of <c>--provider</c>.</param>
/// <param name="BaseUrl">OpenAI-compatible endpoint, or null for providers with their own SDK.</param>
/// <param name="KeyName">The secret that holds the API key, or null when no key is needed.</param>
/// <param name="DefaultModel">Used when <c>--model</c> is not given; null means the model must be chosen.</param>
/// <param name="DefaultEffort">Reasoning effort sent when <c>--effort</c> is not given; null sends none.</param>
public sealed record LlmProvider(string Name, string? BaseUrl, string? KeyName, string? DefaultModel, ReasoningEffort? DefaultEffort);

/// <summary>
/// The providers Amber knows. Gemini and Ollama are reached through their OpenAI-compatible endpoints,
/// so one adapter covers both; Anthropic uses its own SDK.
/// </summary>
public static class LlmProviders
{
    public const string Gemini = "gemini";
    public const string Ollama = "ollama";
    public const string Anthropic = "anthropic";

    public const string GeminiDefaultModel = "gemini-4-hydrogen";

    /// <summary>Free tier, no billing needed. Note: on the free tier, Google may use the content to improve its products.</summary>
    public static readonly LlmProvider GeminiProvider = new(
        Gemini, "https://generativelanguage.googleapis.com/v1beta/openai/", "GEMINI_API_KEY", GeminiDefaultModel, DefaultEffort: null);

    /// <summary>Local and free; the model has to be pulled first (<c>ollama pull &lt;model&gt;</c>).</summary>
    public static readonly LlmProvider OllamaProvider = new(
        Ollama, "http://localhost:11434/v1/", KeyName: null, DefaultModel: null, DefaultEffort: null);

    /// <summary>Paid API. Claude Opus 5.5 always thinks, so effort is set explicitly.</summary>
    public static readonly LlmProvider AnthropicProvider = new(
        Anthropic, BaseUrl: null, "ANTHROPIC_API_KEY", "claude-opus-5-5", ReasoningEffort.Medium);

    public static IReadOnlyList<string> Names { get; } = [Gemini, Ollama, Anthropic];

    public static LlmProvider Get(string name) => name.ToLowerInvariant() switch
    {
        Gemini => GeminiProvider,
        Ollama => OllamaProvider,
        Anthropic => AnthropicProvider,
        _ => throw new AmberGenerationException($"Unknown provider '{name}'. Supported: {string.Join(", ", Names)}."),
    };

    /// <summary>Settings for a provider, filling in its defaults for whatever the user did not specify.</summary>
    public static LlmSettings Settings(string providerName, string? model = null, ReasoningEffort? effort = null, string? baseUrl = null)
    {
        var provider = Get(providerName);
        var chosenModel = model ?? provider.DefaultModel
            ?? throw new AmberGenerationException($"Provider '{provider.Name}' has no default model: pass --model (for example --model qwen2.5-coder:14b).");
        return new LlmSettings(provider.Name, chosenModel, Effort: effort ?? provider.DefaultEffort, BaseUrl: baseUrl);
    }
}
