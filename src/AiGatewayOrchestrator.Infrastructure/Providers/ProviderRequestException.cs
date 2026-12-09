using System.Net;
using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Typed failure for provider HTTP calls (non-success status, invalid payload, timeout,
/// unreachable host). Thrown so the RoutingEngine records the failure and fails over to the
/// next gateway. Messages name the gateway kind only: never credential values or URLs.
/// </summary>
internal sealed class ProviderRequestException(
    string message,
    Exception? innerException = null,
    HttpStatusCode? statusCode = null,
    bool isTimeout = false) : GatewayProviderException(message, statusCode, isTimeout, innerException)
{
    public static ProviderRequestException FromStatus(string gateway, HttpStatusCode statusCode) =>
        new($"{gateway} returned {(int)statusCode} ({statusCode})", statusCode: statusCode);

    public static ProviderRequestException TimedOut(string gateway, Exception innerException) =>
        new($"{gateway} request timed out", innerException, isTimeout: true);

    public static ProviderRequestException Unreachable(string gateway, Exception innerException) =>
        new($"{gateway} could not be reached", innerException);
}
