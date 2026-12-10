namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Storage row of one gateway's circuit breaker (table <c>GatewayHealth</c>). The gateway id is
/// the key and a foreign key to the gateway configuration: the row is deleted with the gateway.
/// No row means healthy.
/// </summary>
internal sealed class GatewayHealthEntity
{
    public Guid GatewayId { get; set; }
    public int ConsecutiveFailures { get; set; }
    public int TripCount { get; set; }
    public DateTimeOffset? DownUntil { get; set; }
    public DateTimeOffset? LastTripAt { get; set; }
    public DateTimeOffset? LastFailureAt { get; set; }
    public string? LastFailureReason { get; set; }
    public DateTimeOffset? LastSuccessAt { get; set; }
    public int Consecutive502 { get; set; }
    public int SessionGeneration { get; set; }
}
