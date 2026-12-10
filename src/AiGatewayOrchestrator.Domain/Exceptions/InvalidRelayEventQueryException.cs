namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>A session timeline read asked for an out-of-range limit or a blank session key.</summary>
public sealed class InvalidRelayEventQueryException(string message) : DomainException(message)
{
    public static InvalidRelayEventQueryException LimitOutOfRange(int value, int min, int max) =>
        new($"Limit must be between {min} and {max}, got {value}.");

    public static InvalidRelayEventQueryException BlankSessionKey() =>
        new("Session key must not be blank.");
}
