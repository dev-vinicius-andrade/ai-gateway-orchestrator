using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;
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
    private static readonly IReadOnlyList<CredentialField> Fields =
    [
        new(AnthropicAuth.ApiKeyKey, Required: true, Secret: true,
            Example: "sk-ant-api03-...", Description: "Anthropic API key, or the key of an Anthropic-compatible service."),
        new(AnthropicAuth.BaseUrlKey, Required: false, Secret: false,
            Example: "https://api.anthropic.com", Description: "Only for an Anthropic-compatible service; leave empty for Anthropic."),
    ];

    public override string ProviderType => AnthropicProviderTypes.ApiKey;

    public override IReadOnlyList<CredentialField> CredentialFields => Fields;
}
