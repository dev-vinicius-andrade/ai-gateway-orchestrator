using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

/// <summary>Each provider declares the credential schema the gateway form and the required-key check use.</summary>
public sealed class ProviderCredentialFieldsTests
{
    private static readonly IOptions<AnthropicGatewayOptions> AnthropicOptions = Options.Create(new AnthropicGatewayOptions());

    [Fact]
    public void AnthropicSubscription_DeclaresTheOAuthToken()
    {
        using var http = new HttpClient();
        var provider = new AnthropicSubscriptionProvider(http, AnthropicOptions);

        Assert.Equal(
            [new CredentialField("oauthAccessToken", true, true, "sk-ant-oat01-...", "Token printed by `claude setup-token`.")],
            provider.CredentialFields);
    }

    [Fact]
    public void AnthropicApiKey_DeclaresTheKeyThenTheOptionalBaseUrl()
    {
        using var http = new HttpClient();
        var provider = new AnthropicApiKeyProvider(http, AnthropicOptions);

        Assert.Equal(
            [
                new CredentialField("apiKey", true, true, "sk-ant-api03-...", "Anthropic API key, or the key of an Anthropic-compatible service."),
                new CredentialField("baseUrl", false, false, "https://api.anthropic.com", "Only for an Anthropic-compatible service; leave empty for Anthropic."),
            ],
            provider.CredentialFields);
    }

    [Fact]
    public void ApiKey_DeclaresTheBaseUrlThenTheKey()
    {
        using var http = new HttpClient();
        var provider = new ApiKeyGatewayProvider(http, Options.Create(new ApiKeyGatewayOptions()));

        Assert.Equal(
            [
                new CredentialField("baseUrl", true, false, "https://api.openai.com", "Base URL of the OpenAI-compatible service, without /v1."),
                new CredentialField("apiKey", true, true, "sk-...", "API key of that service."),
            ],
            provider.CredentialFields);
    }
}
