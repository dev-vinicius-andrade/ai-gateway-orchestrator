namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class NoGatewayProviderFoundException : DomainException
{
    public NoGatewayProviderFoundException(string providerType)
        : base($"No gateway provider registered for type '{providerType}'.")
    {
    }

    public NoGatewayProviderFoundException(string providerType, IReadOnlyCollection<string> supportedTypes)
        : base($"No gateway provider registered for type '{providerType}'. Supported types: {string.Join(", ", supportedTypes)}.")
    {
    }
}
