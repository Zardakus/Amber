using System.ClientModel;
using Amber.Generation.Recording;
using Anthropic;
using Microsoft.Extensions.AI;
using OpenAI;

namespace Amber.Generation;

/// <summary>Creates the <see cref="IChatClient"/> for a run. Everything downstream only sees the abstraction.</summary>
public static class ChatClientFactory
{
    /// <summary>The user-secrets id Amber reads, so keys can stay out of the environment.</summary>
    public const string UserSecretsId = "amber-cli";

    /// <param name="settings">Provider and model.</param>
    /// <param name="mode">Live, record (live and save replies) or replay (saved replies only, no key needed).</param>
    /// <param name="recordingsDirectory">Where replies are saved and read in record and replay modes.</param>
    /// <param name="getSecret">Looks up a secret such as <c>GEMINI_API_KEY</c> (environment variables or user-secrets).</param>
    public static IChatClient Create(LlmSettings settings, LlmMode mode, string recordingsDirectory, Func<string, string?> getSecret)
    {
        if (mode == LlmMode.Replay)
        {
            return new ReplayChatClient(settings, recordingsDirectory);
        }

        var live = CreateLive(settings, getSecret);
        return mode == LlmMode.Record ? new RecordingChatClient(live, settings, recordingsDirectory) : live;
    }

    private static IChatClient CreateLive(LlmSettings settings, Func<string, string?> getSecret)
    {
        var provider = LlmProviders.Get(settings.Provider);
        var apiKey = provider.KeyName is { } keyName ? RequireKey(keyName, getSecret) : "ollama"; // Ollama ignores the key

        if (provider.Name == LlmProviders.Anthropic)
        {
            return new AnthropicClient { ApiKey = apiKey, Timeout = RequestTimeout }.AsIChatClient(settings.Model, settings.MaxOutputTokens);
        }

        var endpoint = new Uri(settings.BaseUrl ?? provider.BaseUrl!);
        var options = new OpenAIClientOptions { Endpoint = endpoint, NetworkTimeout = RequestTimeout };
        return new OpenAIClient(new ApiKeyCredential(apiKey), options).GetChatClient(settings.Model).AsIChatClient();
    }

    /// <summary>
    /// How long one request may take. Models that reason before answering can need minutes for a batch of
    /// several methods, longer than the SDKs' defaults (the OpenAI SDK gives up after 100 seconds).
    /// </summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(10);

    private static string RequireKey(string keyName, Func<string, string?> getSecret)
    {
        var key = getSecret(keyName);
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new AmberGenerationException(
                $"{keyName} is not set. Set the environment variable, or store it with " +
                $"'dotnet user-secrets set {keyName} <key> --id {UserSecretsId}'.");
        }

        return key;
    }
}
