using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Infrastructure.Providers;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class ApiKeyGatewayProviderTests
{
    private readonly ApiKeyGatewayProvider _provider = new();

    [Theory]
    [InlineData("api-key", true)]
    [InlineData("API-KEY", true)]
    [InlineData("anthropic-subscription", false)]
    [InlineData("", false)]
    [InlineData("openai", false)]
    public void CanHandle_ReturnsExpectedResult(string providerType, bool expected) =>
        Assert.Equal(expected, _provider.CanHandle(providerType));

    [Fact]
    public async Task ListModelsAsync_ReturnsEmptyList()
    {
        var models = await _provider.ListModelsAsync();

        Assert.Empty(models);
    }

    [Fact]
    public async Task SendPromptAsync_ThrowsNotImplementedException()
    {
        var prompt = new GatewayPrompt(
            "test", [], "model-1",
            Domain.ValueObjects.EffortLevel.Medium, false);

        var exception = await Assert.ThrowsAsync<NotImplementedException>(
            () => _provider.SendPromptAsync(prompt));

        Assert.Contains("HTTP client integration", exception.Message);
    }
}