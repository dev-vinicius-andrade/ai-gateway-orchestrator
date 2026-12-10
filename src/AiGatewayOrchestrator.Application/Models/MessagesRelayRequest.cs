using System.Text.Json.Nodes;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// An Anthropic Messages request as the client sent it. The body is kept as a JSON object so
/// every field (tools, thinking, cache control, fields added to the API later) reaches the
/// upstream untouched; only <c>model</c> and a missing effort are changed per gateway.
/// </summary>
public sealed record MessagesRelayRequest(JsonObject Body, AnthropicClientHeaders Headers)
{
    /// <summary>The request header Claude Code sends its session id in.</summary>
    public const string SessionIdHeader = "x-claude-code-session-id";

    /// <summary>The client's <see cref="SessionIdHeader"/> value; null when it sent none. Never forwarded upstream.</summary>
    public string? ClientSessionId { get; init; }

    /// <summary>True when the client asked for a server-sent event stream (<c>"stream": true</c>).</summary>
    public bool IsStreaming =>
        Body.TryGetPropertyValue("stream", out var stream)
        && stream?.GetValueKind() == System.Text.Json.JsonValueKind.True;
}
