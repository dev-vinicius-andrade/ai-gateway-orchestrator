using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// Relays Anthropic Messages API calls to the <c>anthropic-subscription</c> gateways in
/// priority order with failover, writing the outcome to the given sink.
/// </summary>
public interface IAnthropicMessagesRelay
{
    /// <summary><c>POST /v1/messages</c>: streamed or not, per the body's <c>stream</c> flag. Records routing history.</summary>
    Task RelayMessagesAsync(MessagesRelayRequest request, IMessagesResponseSink sink, CancellationToken cancellationToken = default);

    /// <summary><c>POST /v1/messages/count_tokens</c>: non-streamed relay with failover, no history.</summary>
    Task RelayCountTokensAsync(MessagesRelayRequest request, IMessagesResponseSink sink, CancellationToken cancellationToken = default);
}
