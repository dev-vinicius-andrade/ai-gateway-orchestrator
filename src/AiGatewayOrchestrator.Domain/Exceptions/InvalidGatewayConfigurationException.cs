namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class InvalidGatewayConfigurationException(string reason) : DomainException(reason)
{
    public static InvalidGatewayConfigurationException Blank(string field) =>
        new($"Gateway configuration '{field}' must not be blank.");

    public static InvalidGatewayConfigurationException TooLong(string field, int maxLength) =>
        new($"Gateway configuration '{field}' must be at most {maxLength} characters.");
}
