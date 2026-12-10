namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class ApiKeyNotFoundException(Guid id) : DomainException($"API key '{id}' was not found.");
