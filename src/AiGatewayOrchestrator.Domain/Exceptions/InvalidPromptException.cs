namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class InvalidPromptException(string reason) : DomainException(reason);
