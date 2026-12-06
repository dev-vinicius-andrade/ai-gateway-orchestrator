namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class GatewayNotFoundException(Guid id) : DomainException($"Gateway configuration '{id}' was not found.");