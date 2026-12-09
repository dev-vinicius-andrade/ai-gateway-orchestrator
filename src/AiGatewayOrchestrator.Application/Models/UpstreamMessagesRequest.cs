using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// One request the relay sends to one Anthropic gateway. <paramref name="Body"/> is the
/// client body (or the continuation body after a mid-stream failure) before the per-gateway
/// changes; the upstream adapter applies the gateway's model, effort default and credentials.
/// </summary>
/// <param name="Stream">True when the reply must be read as a server-sent event stream.</param>
public sealed record UpstreamMessagesRequest(
    GatewayConfiguration Gateway,
    AnthropicMessagesEndpoint Endpoint,
    JsonObject Body,
    AnthropicClientHeaders Headers,
    bool Stream);
