using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// The gateways' circuit breaker (see <see cref="GatewayHealth"/>): the Messages relay and prompt
/// routing report every attempt's outcome and skip gateways the board shows as down. Reports
/// never throw: a failing store is logged and routing goes on. Health changes (down, up, parked,
/// new session) are recorded as timeline events of the reporting call.
/// </summary>
public interface IGatewayHealthTracker
{
    /// <summary>Every gateway's health as of now; an empty (all healthy) board when the store cannot be read.</summary>
    Task<GatewayHealthBoard> GetBoardAsync(CancellationToken cancellationToken = default);

    /// <summary>The gateway answered. Clears its failure streaks and any down period.</summary>
    Task ReportSuccessAsync(GatewayConfiguration gateway, RelayCallContext call, CancellationToken cancellationToken = default);

    /// <summary>
    /// The gateway failed in a way that makes routing fail over (network error, timeout, 401/403/404/408/409/429/5xx/529,
    /// stream death). Never report a request's own fault (400/413), a client cancellation or a skipped gateway.
    /// </summary>
    /// <param name="reason">Credential-free reason.</param>
    /// <param name="statusCode">The HTTP status the gateway answered with; null when none was received.</param>
    Task ReportFailureAsync(GatewayConfiguration gateway, string reason, int? statusCode, RelayCallContext call, CancellationToken cancellationToken = default);

    /// <summary>Forgets the gateway's health, so a down gateway is routable at once.</summary>
    Task ResetAsync(Guid gatewayId, CancellationToken cancellationToken = default);

    /// <summary>The number of trips before a gateway is switched off (the configured cooldowns count).</summary>
    int MaxTrips { get; }
}
