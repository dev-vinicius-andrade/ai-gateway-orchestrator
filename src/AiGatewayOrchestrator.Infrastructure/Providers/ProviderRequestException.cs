namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Typed failure for provider HTTP calls (non-success status, invalid payload, timeout).
/// Thrown so the RoutingEngine records the failure and fails over to the next gateway.
/// </summary>
internal sealed class ProviderRequestException(string message, Exception? innerException = null)
    : Exception(message, innerException);
