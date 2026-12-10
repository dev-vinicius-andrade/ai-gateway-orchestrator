namespace AiGatewayOrchestrator.Application.Models;

/// <summary>Managed API keys look like <c>aigw_</c> followed by 32 random bytes in base64url without padding.</summary>
public static class ApiKeyFormat
{
    public const string Prefix = "aigw_";
    public const int SecretByteCount = 32;

    /// <summary>True when <paramref name="key"/> can be a managed key; anything else is rejected without a lookup.</summary>
    public static bool HasManagedKeyShape(string? key) =>
        key is not null && key.StartsWith(Prefix, StringComparison.Ordinal) && key.Length > Prefix.Length;
}
