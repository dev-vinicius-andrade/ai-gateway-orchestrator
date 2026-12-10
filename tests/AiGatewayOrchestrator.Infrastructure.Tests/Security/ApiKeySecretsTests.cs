using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AiGatewayOrchestrator.Infrastructure.Security;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Security;

public sealed class ApiKeySecretsTests
{
    private readonly ApiKeySecrets _secrets = new();

    [Fact]
    public void Generate_ProducesAigwPrefixedBase64UrlOf32Bytes()
    {
        var secret = _secrets.Generate();

        Assert.StartsWith("aigw_", secret.Key, StringComparison.Ordinal);
        var encoded = secret.Key["aigw_".Length..];
        Assert.Equal(43, encoded.Length);
        Assert.DoesNotContain('=', encoded);
        Assert.Equal(32, Base64Url.DecodeFromChars(encoded).Length);
    }

    [Fact]
    public void Generate_PrefixIsFirst8CharactersOfTheSecretPart()
    {
        var secret = _secrets.Generate();

        Assert.Equal(secret.Key.Substring("aigw_".Length, 8), secret.Prefix);
    }

    [Fact]
    public void Generate_HashIsLowerHexSha256OfTheFullKey()
    {
        var secret = _secrets.Generate();

        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret.Key)));
        Assert.Equal(expected, secret.Hash);
        Assert.Equal(expected, _secrets.ComputeHash(secret.Key));
    }

    [Fact]
    public void Generate_KeysAreUnique() =>
        Assert.NotEqual(_secrets.Generate().Key, _secrets.Generate().Key);

    [Fact]
    public void NewApiKeySecret_ToStringDoesNotRevealTheKey()
    {
        var secret = _secrets.Generate();

        Assert.DoesNotContain(secret.Key, secret.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secret.Hash, secret.ToString(), StringComparison.Ordinal);
    }
}
