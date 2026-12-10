using System.Text.Json;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Api.Relay;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

/// <summary>
/// Anthropic-compatible Messages API (<c>/v1/messages</c>, outside <c>/api</c> because
/// Anthropic clients append these paths to their base URL). Authenticated by the same
/// <c>X-Api-Key</c> scheme as <c>/api</c> (Claude Code sends its key as <c>x-api-key</c>).
/// The body is relayed as raw JSON so no field is lost; responses are the upstream ones, or
/// Anthropic-shaped errors produced by the gateway itself. The body limit matches Anthropic's
/// 32 MB request limit (Kestrel's 30 MB default would refuse long conversations the provider accepts).
/// </summary>
[ApiController]
[Route("v1/messages")]
[RequestSizeLimit(MaxRequestBodyBytes)]
public sealed class MessagesController(IAnthropicMessagesRelay relay) : ControllerBase
{
    /// <summary>Anthropic's Messages API request size limit.</summary>
    public const long MaxRequestBodyBytes = 32L * 1024 * 1024;

    [HttpPost]
    [Produces("application/json", "text/event-stream")]
    public Task SendAsync(CancellationToken cancellationToken) =>
        RelayAsync(relay.RelayMessagesAsync, cancellationToken);

    [HttpPost("count_tokens")]
    [Produces("application/json")]
    public Task CountTokensAsync(CancellationToken cancellationToken) =>
        RelayAsync(relay.RelayCountTokensAsync, cancellationToken);

    private async Task RelayAsync(
        Func<MessagesRelayRequest, IMessagesResponseSink, CancellationToken, Task> relayCall,
        CancellationToken cancellationToken)
    {
        var sink = new HttpResponseMessagesSink(Response);
        var body = await ReadBodyAsync(cancellationToken);
        if (body is null)
        {
            await sink.ReplyAsync(RelayReply.AnthropicError(StatusCodes.Status400BadRequest, "invalid_request_error", "The request body must be a JSON object."), cancellationToken);
            return;
        }

        try
        {
            await relayCall(new MessagesRelayRequest(body, ReadClientHeaders()) { ClientSessionId = ReadClientSessionId() }, sink, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The client went away: the upstream call was cancelled with it; nothing to answer.
        }
    }

    private async Task<JsonObject?> ReadBodyAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await JsonNode.ParseAsync(Request.Body, cancellationToken: cancellationToken) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Claude Code's session id: groups the call on the session timeline, never forwarded upstream.
    private string? ReadClientSessionId() =>
        Request.Headers[MessagesRelayRequest.SessionIdHeader].FirstOrDefault();

    private AnthropicClientHeaders ReadClientHeaders() =>
        new(
            Request.Headers["anthropic-version"].FirstOrDefault(),
            [.. Request.Headers["anthropic-beta"].OfType<string>()]);
}
