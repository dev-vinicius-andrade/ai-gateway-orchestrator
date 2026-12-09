using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// Sends one Messages API request to one Anthropic gateway. Implementations apply the
/// gateway's credentials, model and effort default, and enforce no timeout of their own: the
/// relay owns the first-event and idle timeouts through <paramref name="cancellationToken"/>.
/// </summary>
public interface IAnthropicMessagesUpstream
{
    /// <summary>
    /// Returns once the response headers arrived. Throws a
    /// <see cref="Domain.Exceptions.GatewayProviderException"/> when the gateway cannot be
    /// reached or the credential is missing. Reading <see cref="UpstreamReply.Events"/> throws
    /// <see cref="Exceptions.UpstreamStreamInterruptedException"/> when the connection breaks.
    /// </summary>
    Task<UpstreamReply> SendAsync(UpstreamMessagesRequest request, CancellationToken cancellationToken = default);
}
