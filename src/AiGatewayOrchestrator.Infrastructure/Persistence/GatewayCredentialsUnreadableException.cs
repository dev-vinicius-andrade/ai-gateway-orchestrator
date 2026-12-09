namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Thrown when the stored credentials of a gateway configuration cannot be turned back into
/// a credentials dictionary: the encrypted payload does not unprotect with the current Data
/// Protection key ring (missing, rotated away or foreign keys, tampered value) or the stored
/// JSON is malformed. Never carries the stored value or any secret.
/// </summary>
public sealed class GatewayCredentialsUnreadableException(Guid gatewayId, string reason, Exception innerException)
    : Exception($"Stored credentials for gateway configuration '{gatewayId}' could not be read: {reason}", innerException)
{
    public Guid GatewayId { get; } = gatewayId;
}
