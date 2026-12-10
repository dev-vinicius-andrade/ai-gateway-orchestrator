using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// Records session timeline events without ever blocking or failing the caller: events are
/// stamped in order and queued in memory, a background writer stores them.
/// </summary>
public interface IRelayEventRecorder
{
    void Record(RelayCallContext call, RelayEventDraft draft);
}
