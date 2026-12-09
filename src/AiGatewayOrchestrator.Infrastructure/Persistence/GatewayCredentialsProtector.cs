using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Encrypts gateway credentials for storage with ASP.NET Core Data Protection. Stored format:
/// <c>enc:v1:</c> followed by the protected JSON payload. A stored value without that prefix is
/// a legacy plaintext JSON row: it is read as-is and comes back encrypted on the next save.
/// </summary>
internal sealed class GatewayCredentialsProtector(IDataProtectionProvider dataProtectionProvider)
{
    public const string Purpose = "AiGatewayOrchestrator.GatewayCredentials.v1";
    public const string EncryptedPrefix = "enc:v1:";

    private const string KeyRingMismatchReason =
        "the encrypted value does not decrypt with the current Data Protection key ring " +
        "(keys missing or different from the ones used to encrypt it, or the value was altered).";

    private const string MalformedJsonReason = "the stored credentials are not a valid JSON object of strings.";

    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector(Purpose);

    public string Protect(IReadOnlyDictionary<string, string> credentials) =>
        EncryptedPrefix + _protector.Protect(JsonSerializer.Serialize(credentials));

    public IReadOnlyDictionary<string, string> Unprotect(Guid gatewayId, string storedValue)
    {
        var json = IsEncrypted(storedValue)
            ? Decrypt(gatewayId, storedValue[EncryptedPrefix.Length..])
            : storedValue;

        return Deserialize(gatewayId, json);
    }

    public static bool IsEncrypted(string storedValue) =>
        storedValue.StartsWith(EncryptedPrefix, StringComparison.Ordinal);

    private string Decrypt(Guid gatewayId, string payload)
    {
        try
        {
            return _protector.Unprotect(payload);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            throw new GatewayCredentialsUnreadableException(gatewayId, KeyRingMismatchReason, exception);
        }
    }

    private static IReadOnlyDictionary<string, string> Deserialize(Guid gatewayId, string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>();
        }
        catch (JsonException exception)
        {
            throw new GatewayCredentialsUnreadableException(gatewayId, MalformedJsonReason, exception);
        }
    }
}
