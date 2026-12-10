using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Domain.ValueObjects;

/// <summary>
/// The admin's sign-in name: trimmed, 1 to <see cref="MaxLength"/> characters. Usernames are unique
/// ignoring case; <see cref="Normalized"/> is the form compared and indexed.
/// </summary>
public readonly record struct AdminUsername
{
    public const int MaxLength = 64;

    public string Value { get; }

    /// <summary>The case-insensitive comparison key (upper case, invariant culture).</summary>
    public string Normalized => Normalize(Value);

    private AdminUsername(string value) => Value = value;

    public static AdminUsername From(string? value)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length is 0 or > MaxLength)
            throw InvalidAdminAccountException.UsernameLength(MaxLength);

        return new AdminUsername(trimmed);
    }

    /// <summary>The comparison key of any typed username, valid or not (sign-in looks up by it).</summary>
    public static string Normalize(string? value) => (value?.Trim() ?? "").ToUpperInvariant();

    public override string ToString() => Value;
}
