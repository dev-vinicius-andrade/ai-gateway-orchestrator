using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Infrastructure.Security;

/// <summary>
/// <c>aigw_</c> + 32 bytes from the cryptographic generator in base64url without padding. Keys
/// carry 256 bits of entropy, so a plain SHA-256 (no salt, no stretching) is a safe lookup hash.
/// </summary>
internal sealed class ApiKeySecrets : IApiKeySecrets
{
    public NewApiKeySecret Generate()
    {
        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ApiKeyFormat.SecretByteCount));
        var key = ApiKeyFormat.Prefix + secret;

        return new NewApiKeySecret(key, secret[..ApiKey.PrefixLength], ComputeHash(key));
    }

    public string ComputeHash(string key) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
