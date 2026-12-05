using Microsoft.Extensions.AI;

namespace Amber.Generation.Tests;

public class LlmProvidersTests
{
    [Fact]
    public void Default_IsGeminiFreeTier_WithoutAnEffortSetting()
    {
        var settings = new LlmSettings();

        Assert.Equal("gemini", settings.Provider);
        Assert.Equal(LlmProviders.GeminiDefaultModel, settings.Model);
        Assert.Null(settings.Effort);
        Assert.Null(settings.ToChatOptions().Reasoning);
    }

    [Fact]
    public void Settings_FillsInTheProviderDefaults()
    {
        Assert.Equal(new LlmSettings(), LlmProviders.Settings("gemini"));
        Assert.Equal(ReasoningEffort.Medium, LlmProviders.Settings("anthropic").Effort);
        Assert.Equal("claude-opus-5-5", LlmProviders.Settings("Anthropic").Model);
    }

    [Fact]
    public void Settings_KeepsWhatTheUserChose()
    {
        var settings = LlmProviders.Settings("gemini", "gemini-3.8-flash", ReasoningEffort.Low, "http://proxy/v1/");

        Assert.Equal(("gemini-3.8-flash", ReasoningEffort.Low, "http://proxy/v1/"), (settings.Model, settings.Effort, settings.BaseUrl));
        Assert.Equal(ReasoningEffort.Low, settings.ToChatOptions().Reasoning?.Effort);
    }

    [Fact]
    public void Ollama_RequiresAModel()
    {
        var exception = Assert.Throws<AmberGenerationException>(() => LlmProviders.Settings("ollama"));

        Assert.Contains("pass --model", exception.Message, StringComparison.Ordinal);
        Assert.Equal("qwen2.5-coder:14b", LlmProviders.Settings("ollama", "qwen2.5-coder:14b").Model);
    }

    [Fact]
    public void Ollama_NeedsNoKey()
    {
        using var client = ChatClientFactory.Create(LlmProviders.Settings("ollama", "llama3.2"), LlmMode.Live, string.Empty, _ => null);

        Assert.NotNull(client);
    }

    [Fact]
    public void UnknownProvider_IsRejected()
    {
        var exception = Assert.Throws<AmberGenerationException>(() => LlmProviders.Get("gpt"));

        Assert.Contains("Supported: gemini, ollama, anthropic", exception.Message, StringComparison.Ordinal);
    }
}
