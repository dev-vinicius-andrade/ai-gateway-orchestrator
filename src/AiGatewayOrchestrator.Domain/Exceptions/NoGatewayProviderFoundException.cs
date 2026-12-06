namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class NoGatewayProviderFoundException(string providerType) : DomainException($"No gateway provider registered for type '{providerType}'.");