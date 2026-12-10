using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class AnthropicAuthTests
{
    private const string Key = "sk-third-party-secret";
    private static readonly AnthropicGatewayOptions Options = new() { BaseUrl = "http://fake-anthropic:9000" };

    private static Dictionary<string, string> Credentials(string? baseUrl = null, string key = Key)
    {
        var credentials = new Dictionary<string, string> { ["apiKey"] = key, ["oauthAccessToken"] = key };
        if (baseUrl is not null)
            credentials["baseUrl"] = baseUrl;
        return credentials;
    }

    private static HttpRequestMessage Apply(string providerType, IReadOnlyDictionary<string, string> credentials)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "http://ignored");
        AnthropicAuth.Apply(request, providerType, credentials, []);
        return request;
    }

    [Fact]
    public void ApiKey_WithoutBaseUrl_UsesConfiguredBaseUrlAndXApiKeyOnly()
    {
        var credentials = Credentials();

        using var request = Apply("anthropic-api-key", credentials);

        Assert.Equal("http://fake-anthropic:9000/v1/messages", AnthropicAuth.Url(Options, "anthropic-api-key", credentials, "v1/messages"));
        Assert.Equal(Key, request.Headers.GetValues("x-api-key").Single());
        Assert.Null(request.Headers.Authorization);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ApiKey_BlankBaseUrl_IsTreatedAsAbsent(string baseUrl)
    {
        var credentials = Credentials(baseUrl);

        using var request = Apply("anthropic-api-key", credentials);

        Assert.Equal("http://fake-anthropic:9000", AnthropicAuth.ResolveBaseUrl(Options, "anthropic-api-key", credentials));
        Assert.Null(request.Headers.Authorization);
    }

    [Theory]
    [InlineData("https://ghostcli.example", "https://ghostcli.example/v1/messages")]
    [InlineData("https://ghostcli.example/", "https://ghostcli.example/v1/messages")]
    [InlineData("http://proxy.local:8080/anthropic", "http://proxy.local:8080/anthropic/v1/messages")]
    public void ApiKey_WithBaseUrl_UsesItAndSendsTheKeyInBothHeaders(string baseUrl, string expectedUrl)
    {
        var credentials = Credentials(baseUrl);

        using var request = Apply("anthropic-api-key", credentials);

        Assert.Equal(expectedUrl, AnthropicAuth.Url(Options, "anthropic-api-key", credentials, "v1/messages"));
        Assert.Equal(Key, request.Headers.GetValues("x-api-key").Single());
        Assert.Equal($"Bearer {Key}", request.Headers.Authorization?.ToString());
    }

    [Fact]
    public void Subscription_IgnoresBaseUrl()
    {
        var credentials = Credentials("https://ghostcli.example");

        using var request = Apply("anthropic-subscription", credentials);

        Assert.Equal("http://fake-anthropic:9000/v1/messages", AnthropicAuth.Url(Options, "anthropic-subscription", credentials, "v1/messages"));
        Assert.Equal($"Bearer {Key}", request.Headers.Authorization?.ToString());
        Assert.False(request.Headers.Contains("x-api-key"));
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://ghostcli.example")]
    [InlineData("/relative/path")]
    public void ApiKey_InvalidBaseUrl_ThrowsWithoutTheValue(string baseUrl)
    {
        var ex = Assert.Throws<ProviderRequestException>(
            () => AnthropicAuth.Url(Options, "anthropic-api-key", Credentials(baseUrl), "v1/messages"));

        Assert.Contains("'baseUrl'", ex.Message);
        Assert.DoesNotContain(baseUrl, ex.Message);
        Assert.DoesNotContain(Key, ex.Message);
    }

    [Fact]
    public void ApplyThirdPartyKey_SendsBothHeaders()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://ignored");

        AnthropicAuth.ApplyThirdPartyKey(request, Key);

        Assert.Equal(Key, request.Headers.GetValues("x-api-key").Single());
        Assert.Equal($"Bearer {Key}", request.Headers.Authorization?.ToString());
    }
}
