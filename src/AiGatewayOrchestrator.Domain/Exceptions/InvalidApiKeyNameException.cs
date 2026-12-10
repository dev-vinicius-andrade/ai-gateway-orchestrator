namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class InvalidApiKeyNameException : DomainException
{
    private InvalidApiKeyNameException(string message)
        : base(message)
    {
    }

    public static InvalidApiKeyNameException Blank() =>
        new("API key name must not be blank.");

    public static InvalidApiKeyNameException TooLong(int maxLength) =>
        new($"API key name must be at most {maxLength} characters.");
}
