using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// A served routing: the gateway's response, which gateway answered, how many gateways were
/// tried (including the one that answered) and the id of the routing history entry recorded
/// for it (<see langword="null"/> when recording failed or was skipped).
/// </summary>
public sealed record RoutingResult(
    GatewayResponse Response,
    string ServedByGatewayName,
    int Attempts,
    Guid? HistoryEntryId);
