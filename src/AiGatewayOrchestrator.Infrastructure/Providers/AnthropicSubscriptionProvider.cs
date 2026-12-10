using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>Anthropic through a Claude subscription: credential <c>oauthAccessToken</c>, sent as a Bearer token.</summary>
internal sealed class AnthropicSubscriptionProvider(HttpClient http, IOptions<AnthropicGatewayOptions> options)
    : AnthropicGatewayProvider(http, options)
{
    private static readonly IReadOnlyList<CredentialField> Fields =
    [
        new(AnthropicAuth.OAuthTokenKey, Required: true, Secret: true,
            Example: "sk-ant-oat01-...", Description: "Token printed by `claude setup-token`."),
    ];

    public override string ProviderType => AnthropicProviderTypes.Subscription;

    public override IReadOnlyList<CredentialField> CredentialFields => Fields;
}
