namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// What an Anthropic gateway answered: either a complete reply (any non-2xx status, or a
/// non-streaming 2xx) with its body verbatim, or a 2xx event stream. A streaming reply owns
/// the underlying HTTP response, so disposing the reply releases the connection even when the
/// relay stops reading early (failover, client disconnect).
/// </summary>
public sealed class UpstreamReply : IDisposable
{
    private readonly IDisposable? _owner;

    private UpstreamReply(int statusCode, string? body, string? contentType, IAsyncEnumerable<ServerSentEvent>? events, IDisposable? owner)
    {
        StatusCode = statusCode;
        Body = body;
        ContentType = contentType;
        Events = events;
        _owner = owner;
    }

    public int StatusCode { get; }

    /// <summary>The verbatim response body of a complete reply; null for a stream.</summary>
    public string? Body { get; }

    public string? ContentType { get; }

    /// <summary>The parsed events of a streaming reply; null for a complete reply.</summary>
    public IAsyncEnumerable<ServerSentEvent>? Events { get; }

    public bool IsSuccess => StatusCode is >= 200 and < 300;

    public static UpstreamReply Completed(int statusCode, string body, string? contentType) =>
        new(statusCode, body, contentType, events: null, owner: null);

    public static UpstreamReply Streaming(IAsyncEnumerable<ServerSentEvent> events, IDisposable? owner = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        return new UpstreamReply(200, body: null, "text/event-stream", events, owner);
    }

    public void Dispose() => _owner?.Dispose();
}
