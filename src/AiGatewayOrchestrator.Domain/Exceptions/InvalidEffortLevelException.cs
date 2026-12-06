namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class InvalidEffortLevelException(string value) : DomainException($"Unknown effort level '{value}'.");