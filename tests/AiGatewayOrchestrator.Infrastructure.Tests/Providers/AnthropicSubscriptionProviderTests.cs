using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Infrastructure.Providers;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class AnthropicSubscriptionProviderTests
{
    private readonly AnthropicSubscriptionProvider _provider = new();

    [Theory]
    [InlineData("anthropic-subscription", true)]
    [InlineData("ANTHROPIC-SUBSCRIPTION", true)]
    [InlineData("api-key", false)]
    [InlineData("", false)]
    [InlineData("openai", false)]
    public void CanHandle_ReturnsExpectedResult(string providerType, bool expected) =>
        Assert.Equal(expected, _provider.CanHandle(providerType));

    [Fact]
    public async Task ListModelsAsync_ReturnsKnownAnthropicModels()
    {
        var models = await _provider.ListModelsAsync();

        Assert.Equal(3, models.Count);
        Assert.Contains(models, m => m.Id == "claude-sonnet-4-5");
        Assert.Contains(models, m => m.Id == "claude-opus-4-5");
        Assert.Contains(models, m => m.Id == "claude-haiku-4-5");
    }

    [Fact]
    public async Task ListModelsAsync_OpusSupportsUltraMode()
    {
        var models = await _provider.ListModelsAsync();
        var opus = models.First(m => m.Id == "claude-opus-4-5");

        Assert.True(opus.SupportsUltraMode);
    }

    [Fact]
    public async Task ListModelsAsync_SonnetAndHaikuDoNotSupportUltraMode()
    {
        var models = await _provider.ListModelsAsync();

        Assert.All(models.Where(m => m.Id != "claude-opus-4-5"), m => Assert.False(m.SupportsUltraMode));
    }

    [Fact]
    public async Task SendPromptAsync_ThrowsNotImplementedException()
    {
        var prompt = new GatewayPrompt("test", [], "claude-sonnet-4-5", Domain.ValueObjects.EffortLevel.Medium, false);

        var exception = await Assert.ThrowsAsync<NotImplementedException>(
            () => _provider.SendPromptAsync(prompt));

        Assert.Contains("OAuth flow", exception.Message);
    }
}