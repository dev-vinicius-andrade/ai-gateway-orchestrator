using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Anthropic through an Anthropic API key (pay per token): credential <c>apiKey</c>, sent as
/// <c>x-api-key</c>; an optional <c>baseUrl</c> credential points it at an Anthropic-compatible
/// service instead (see <see cref="AnthropicAuth"/>).
/// </summary>
internal sealed class AnthropicApiKeyProvider(HttpClient http, IOptions<AnthropicGatewayOptions> options)
    : AnthropicGatewayProvider(http, options)
{
    public override string ProviderType => AnthropicProviderTypes.ApiKey;
}
