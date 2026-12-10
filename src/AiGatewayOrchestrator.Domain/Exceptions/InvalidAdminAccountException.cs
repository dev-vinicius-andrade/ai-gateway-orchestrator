namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>An admin username or password breaks the account rules. Messages never echo the password.</summary>
public sealed class InvalidAdminAccountException : DomainException
{
    private InvalidAdminAccountException(string message)
        : base(message)
    {
    }

    public static InvalidAdminAccountException UsernameLength(int maxLength) =>
        new($"Username must be between 1 and {maxLength} characters.");

    public static InvalidAdminAccountException PasswordTooShort(int minLength) =>
        new($"Password must be at least {minLength} characters.");

    public static InvalidAdminAccountException PasswordTooLong(int maxLength) =>
        new($"Password must be at most {maxLength} characters.");
}
