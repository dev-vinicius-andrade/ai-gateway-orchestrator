using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Domain.ValueObjects;

/// <summary>
/// A new admin password: <see cref="MinLength"/> to <see cref="MaxLength"/> characters, never trimmed.
/// Only its hash is stored; <see cref="ToString"/> never reveals it.
/// </summary>
public readonly record struct AdminPassword
{
    public const int MinLength = 12;
    public const int MaxLength = 256;

    public string Value { get; }

    private AdminPassword(string value) => Value = value;

    public static AdminPassword From(string? value)
    {
        var password = value ?? "";
        if (password.Length < MinLength)
            throw InvalidAdminAccountException.PasswordTooShort(MinLength);
        if (password.Length > MaxLength)
            throw InvalidAdminAccountException.PasswordTooLong(MaxLength);

        return new AdminPassword(password);
    }

    public override string ToString() => "AdminPassword(redacted)";
}
