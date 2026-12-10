namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>The first-run setup code did not match. The message never contains the expected or the provided code.</summary>
public sealed class InvalidSetupCodeException : DomainException
{
    private InvalidSetupCodeException(string message)
        : base(message)
    {
    }

    public static InvalidSetupCodeException NotValid() =>
        new("The setup code is not valid.");

    /// <summary>The attempt limit was reached and the code was replaced by a new one.</summary>
    public static InvalidSetupCodeException Replaced() =>
        new("The setup code is not valid. A new code was written to the API log.");
}
