using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// The client side of a relayed Messages call, so the relay decides what to send and when
/// without depending on the HTTP stack. A call ends with either one
/// <see cref="ReplyAsync"/> or a sequence of <see cref="WriteEventAsync"/> calls, never both.
/// </summary>
public interface IMessagesResponseSink
{
    /// <summary>Sends a complete response (status, content type and body).</summary>
    Task ReplyAsync(RelayReply reply, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes one event and flushes it. The first call commits the response as
    /// <c>200 text/event-stream</c>; after that the status can no longer change.
    /// </summary>
    Task WriteEventAsync(ServerSentEvent sseEvent, CancellationToken cancellationToken = default);
}
