using AiGatewayOrchestrator.Api.Authentication;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class ApiKeyComparisonTests
{
    private const string Expected = GatewayApiFactory.TestApiKey;

    [Fact]
    public void KeysMatch_SameKey_ReturnsTrue() =>
        Assert.True(ApiKeyAuthenticationHandler.KeysMatch(Expected, Expected));

    [Theory]
    [InlineData("test-api-key-0123456788")]
    [InlineData("TEST-API-KEY-0123456789")]
    [InlineData("")]
    [InlineData("t")]
    [InlineData("test-api-key-012345678")]
    [InlineData("test-api-key-0123456789-and-much-longer-than-the-expected-key")]
    public void KeysMatch_DifferentKeyOfAnyLength_ReturnsFalse(string provided) =>
        Assert.False(ApiKeyAuthenticationHandler.KeysMatch(provided, Expected));

    [Fact]
    public void KeysMatch_NullProvidedKey_ReturnsFalse() =>
        Assert.False(ApiKeyAuthenticationHandler.KeysMatch(null, Expected));
}
