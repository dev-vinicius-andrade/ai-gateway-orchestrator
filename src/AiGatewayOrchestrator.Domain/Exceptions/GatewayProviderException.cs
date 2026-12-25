using System.Net;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>
/// A gateway provider call failed (non-success HTTP status, timeout, unreachable host,
/// missing credential or unreadable payload). The message is always safe to show: it never
/// carries credential values or URLs. Concrete provider adapters derive from this type.
/// </summary>
public abstract class GatewayProviderException(
    string message,
    HttpStatusCode? statusCode = null,
    bool isTimeout = false,
    Exception? innerException = null) : DomainException(message, innerException)
{
    /// <summary>HTTP status the gateway answered with; null when no response was received.</summary>
    public HttpStatusCode? StatusCode { get; } = statusCode;

    /// <summary>True when the gateway did not answer in time.</summary>
    public bool IsTimeout { get; } = isTimeout;

    /// <summary>Tokens the gateway reported for the failed call (e.g. an empty reply); none for most failures.</summary>
    public TokenUsage Usage { get; init; } = TokenUsage.None;
}
