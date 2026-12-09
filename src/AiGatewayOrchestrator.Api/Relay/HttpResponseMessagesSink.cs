using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using Microsoft.AspNetCore.Http.Features;

namespace AiGatewayOrchestrator.Api.Relay;

/// <summary>
/// Writes a relayed Messages call to the HTTP response: a complete reply, or a server-sent
/// event stream committed (200, <c>text/event-stream</c>, no buffering) on the first event
/// and flushed after every event so the client sees tokens as they arrive.
/// </summary>
internal sealed class HttpResponseMessagesSink(HttpResponse response) : IMessagesResponseSink
{
    public async Task ReplyAsync(RelayReply reply, CancellationToken cancellationToken = default)
    {
        response.StatusCode = reply.StatusCode;
        response.ContentType = reply.ContentType;
        await response.WriteAsync(reply.Body, cancellationToken);
    }

    public async Task WriteEventAsync(ServerSentEvent sseEvent, CancellationToken cancellationToken = default)
    {
        await StartStreamOnceAsync(cancellationToken);
        await response.WriteAsync(sseEvent.ToWireFormat(), cancellationToken);
        await response.Body.FlushAsync(cancellationToken);
    }

    private async Task StartStreamOnceAsync(CancellationToken cancellationToken)
    {
        if (response.HasStarted)
            return;

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream; charset=utf-8";
        response.Headers.CacheControl = "no-cache";
        response.HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        await response.StartAsync(cancellationToken);
    }
}
