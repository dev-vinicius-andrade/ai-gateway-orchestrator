namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// The Anthropic protocol headers the client sent that the relay forwards upstream. The
/// client's own credentials (<c>x-api-key</c>, <c>authorization</c>) are deliberately not part
/// of this type: they authenticate against this gateway and must never reach a provider.
/// </summary>
/// <param name="Version">The client's <c>anthropic-version</c>, or null when it sent none.</param>
/// <param name="Beta">Every <c>anthropic-beta</c> value the client sent (may be comma-joined).</param>
public sealed record AnthropicClientHeaders(string? Version, IReadOnlyList<string> Beta)
{
    public static readonly AnthropicClientHeaders None = new(Version: null, Beta: []);
}
