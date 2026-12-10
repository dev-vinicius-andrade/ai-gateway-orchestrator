using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// Runs one protocol check against a gateway with its own stored credentials. Each call has
/// its own deadline, linked to <c>cancellationToken</c>; failures (HTTP errors, timeouts,
/// missing credentials) come back as a failed <see cref="CompatibilityCheckResult"/>, never as
/// an exception. Only the caller's own cancellation throws.
/// </summary>
public interface IGatewayCompatibilityProbe
{
    /// <summary>The base URL the checks use for this gateway (not a secret); null when it cannot be resolved.</summary>
    string? ResolveBaseUrl(GatewayConfiguration gateway);

    Task<CompatibilityCheckResult> RunAsync(
        GatewayConfiguration gateway,
        CompatibilityCheck check,
        CancellationToken cancellationToken = default);
}
