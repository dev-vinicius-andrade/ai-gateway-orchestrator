using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class ApiKeyAuthenticationTests
{
    private const string ProtectedRoute = "/api/gateway-configurations";
    private const string HealthRoute = "/healthz";
    private const string OpenApiRoute = "/openapi/v1.json";

    [Fact]
    public async Task ApiRequest_WithoutKey_Returns401ProblemDetails()
    {
        using var factory = new GatewayApiFactory();
        factory.UseConfigurations();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(ProtectedRoute);

        await AssertUnauthorizedProblemDetailsAsync(response);
        await factory.Repository.DidNotReceiveWithAnyArgs().GetAllOrderedByPriorityAsync(default);
    }

    [Theory]
    [InlineData("wrong-key")]
    [InlineData("")]
    [InlineData("test-api-key-0123456788")]
    [InlineData("TEST-API-KEY-0123456789")]
    [InlineData("test-api-key-0123456789 ")]
    [InlineData("test-api-key-012345678")]
    public async Task ApiRequest_WithWrongKey_Returns401WithoutEchoingKeys(string wrongKey)
    {
        using var factory = new GatewayApiFactory();
        factory.UseConfigurations();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation(GatewayApiFactory.ApiKeyHeader, wrongKey);

        using var response = await client.GetAsync(ProtectedRoute);

        await AssertUnauthorizedProblemDetailsAsync(response);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(GatewayApiFactory.TestApiKey, raw);
        Assert.True(wrongKey.Length == 0 || !raw.Contains(wrongKey, StringComparison.Ordinal));
        await factory.Repository.DidNotReceiveWithAnyArgs().GetAllOrderedByPriorityAsync(default);
    }

    [Fact]
    public async Task ApiRequest_WithKeySentTwice_Returns401()
    {
        using var factory = new GatewayApiFactory();
        factory.UseConfigurations();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(GatewayApiFactory.ApiKeyHeader, [GatewayApiFactory.TestApiKey, GatewayApiFactory.TestApiKey]);

        using var response = await client.GetAsync(ProtectedRoute);

        await AssertUnauthorizedProblemDetailsAsync(response);
    }

    [Fact]
    public async Task ApiRequest_WithKey_Returns200()
    {
        using var factory = new GatewayApiFactory();
        factory.UseConfigurations();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(ProtectedRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task UnknownApiRoute_WithoutKey_Returns401()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(GatewayApiFactory.TestApiKey, "Development")]
    [InlineData(GatewayApiFactory.TestApiKey, "Production")]
    [InlineData(null, "Development")]
    public async Task Healthz_WithoutKey_Returns200(string? apiKey, string environment)
    {
        using var factory = new GatewayApiFactory(apiKey, environment);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(HealthRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ApiRequest_WithKey_InProduction_Returns200()
    {
        using var factory = new GatewayApiFactory(environment: "Production");
        factory.UseConfigurations();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(ProtectedRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The Development "no key, no auth" mode is gone: without Auth:ApiKey the API still starts
    // in every environment and still requires a session or a managed key.
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task WithoutLegacyKey_StartsAndStillRequiresAuthentication(string environment)
    {
        using var factory = new GatewayApiFactory(apiKey: null, environment);
        factory.UseConfigurations();
        using var client = factory.CreateClient();

        using var protectedResponse = await client.GetAsync(ProtectedRoute);
        using var health = await client.GetAsync(HealthRoute);

        await AssertUnauthorizedProblemDetailsAsync(protectedResponse);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        await factory.Repository.DidNotReceiveWithAnyArgs().GetAllOrderedByPriorityAsync(default);
    }

    [Fact]
    public async Task WithoutLegacyKey_AnyXApiKeyIsRejected()
    {
        using var factory = new GatewayApiFactory(apiKey: null);
        factory.UseConfigurations();
        using var client = factory.CreateClientWithKey("");

        using var response = await client.GetAsync(ProtectedRoute);

        await AssertUnauthorizedProblemDetailsAsync(response);
    }

    [Fact]
    public async Task LegacyKeyConfigured_WarnsOnceAtStartupWithoutTheKey()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(HealthRoute);

        var warning = Assert.Single(factory.Logs.Entries, entry => entry.Message.Contains("Auth:ApiKey", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("managed API key", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayApiFactory.TestApiKey, warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoLegacyKey_NoLegacyWarning()
    {
        using var factory = new GatewayApiFactory(apiKey: null);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(HealthRoute);

        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains("Auth:ApiKey", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Logs_NeverContainProvidedOrExpectedKey()
    {
        const string wrongKey = "wrong-key-that-must-not-be-logged";
        using var factory = new GatewayApiFactory();
        factory.UseConfigurations();
        using var anonymous = factory.CreateClient();
        anonymous.DefaultRequestHeaders.Add(GatewayApiFactory.ApiKeyHeader, wrongKey);
        using var authenticated = factory.CreateAuthenticatedClient();

        using var rejected = await anonymous.GetAsync(ProtectedRoute);
        using var accepted = await authenticated.GetAsync(ProtectedRoute);

        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.NotEmpty(factory.Logs.Entries);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains(wrongKey, StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains(GatewayApiFactory.TestApiKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task OpenApiDocument_IsMappedInDevelopment()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(OpenApiRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task OpenApiDocument_IsNotMappedOutsideDevelopment()
    {
        using var factory = new GatewayApiFactory(environment: "Production");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(OpenApiRoute);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task AssertUnauthorizedProblemDetailsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(401, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Unauthorized", body.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("detail").GetString()));
    }
}
