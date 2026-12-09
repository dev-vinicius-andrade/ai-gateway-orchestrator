namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class InvalidRoutingHistoryLimitException(int value, int min, int max)
    : DomainException($"Routing history limit must be between {min} and {max}, got {value}.");
