namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class InvalidPriorityException(int value) : DomainException($"Priority must be >= 1, got {value}.");