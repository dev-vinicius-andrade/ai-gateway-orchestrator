using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// One request the relay sends to one Anthropic gateway. <paramref name="Body"/> is the
/// client body (or the continuation body after a mid-stream failure) before the per-gateway
/// changes; the upstream adapter applies the attempt's model (<see cref="ModelId"/>), the
/// gateway's effort default and credentials.
/// </summary>
/// <param name="Stream">True when the reply must be read as a server-sent event stream.</param>
public sealed record UpstreamMessagesRequest(
    GatewayConfiguration Gateway,
    AnthropicMessagesEndpoint Endpoint,
    JsonObject Body,
    AnthropicClientHeaders Headers,
    bool Stream)
{
    /// <summary>
    /// The gateway's upstream session generation (0 until repeated HTTP 502 answers started a new
    /// session). The adapter sends each generation over its own connections, so a new generation
    /// never reuses a connection of an older one.
    /// </summary>
    public int SessionGeneration { get; init; }

    /// <summary>
    /// The model this attempt asks for: the gateway's mapped model for the client's requested
    /// one, its primary model or one of its fallbacks.
    /// Null sends the gateway's primary model (<see cref="GatewayConfiguration.ModelId"/>).
    /// </summary>
    public string? ModelId { get; init; }

    /// <summary>
    /// True when the gateway's effort is added to a request whose client set none. False for a
    /// mapped model: small models may refuse an effort. An effort the client sent always passes through.
    /// </summary>
    public bool AddDefaultEffort { get; init; } = true;
}
