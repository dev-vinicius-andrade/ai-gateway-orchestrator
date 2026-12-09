using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>Anthropic through a Claude subscription: credential <c>oauthAccessToken</c>, sent as a Bearer token.</summary>
internal sealed class AnthropicSubscriptionProvider(HttpClient http, IOptions<AnthropicGatewayOptions> options)
    : AnthropicGatewayProvider(http, options)
{
    public override string ProviderType => AnthropicProviderTypes.Subscription;
}
