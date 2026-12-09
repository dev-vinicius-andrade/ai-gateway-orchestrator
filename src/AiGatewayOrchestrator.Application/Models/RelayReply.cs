using System.Text.Json.Nodes;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// A complete (non-streamed) response the relay hands to the client: either an upstream
/// reply relayed verbatim or an error produced by the gateway itself. Gateway-produced errors
/// use Anthropic's error shape so Anthropic clients (Claude Code) understand them.
/// </summary>
public sealed record RelayReply(int StatusCode, string Body, string ContentType)
{
    private const string JsonContentType = "application/json";

    public static RelayReply Verbatim(UpstreamReply reply) =>
        new(reply.StatusCode, reply.Body ?? "", reply.ContentType ?? JsonContentType);

    /// <summary><c>{"type":"error","error":{"type":"...","message":"..."}}</c> with the given status.</summary>
    public static RelayReply AnthropicError(int statusCode, string errorType, string message) =>
        new(statusCode, ToErrorJson(errorType, message), JsonContentType);

    /// <summary>The <c>error</c> payload shared by error replies and the stream's <c>error</c> event.</summary>
    public static string ToErrorJson(string errorType, string message) =>
        new JsonObject
        {
            ["type"] = "error",
            ["error"] = new JsonObject { ["type"] = errorType, ["message"] = message },
        }.ToJsonString();
}
