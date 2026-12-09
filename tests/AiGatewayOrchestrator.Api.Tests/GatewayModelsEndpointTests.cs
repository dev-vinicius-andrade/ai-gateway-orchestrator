using System.Net;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class GatewayModelsEndpointTests
{
    private const string Secret = "stored-oauth-secret";

    private static readonly IReadOnlyDictionary<string, string> StoredCredentials =
        new Dictionary<string, string> { ["oauthAccessToken"] = Secret };

    private static string ModelsRoute(Guid id) => $"/api/gateway-configurations/{id}/models";

    private static GatewayConfiguration Store(GatewayApiFactory factory, string providerType = "primary")
    {
        var configuration = GatewayApiFactory.CreateConfiguration(providerType, 1, "model-primary", StoredCredentials);
        factory.Repository.GetByIdAsync(configuration.Id, Arg.Any<CancellationToken>()).Returns(configuration);
        return configuration;
    }

    [Fact]
    public async Task GetModels_ReturnsModelsSeenWithStoredCredentials()
    {
        using var factory = new GatewayApiFactory();
        var provider = factory.AddProvider("primary");
        provider.ListModelsAsync(StoredCredentials, Arg.Any<CancellationToken>())
            .Returns([new ModelInfo("claude-opus-5-5", "Claude Opus 5.5", true)]);
        var configuration = Store(factory);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(ModelsRoute(configuration.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var model = Assert.Single(body.RootElement.EnumerateArray());
        Assert.Equal("claude-opus-5-5", model.GetProperty("id").GetString());
        Assert.Equal("Claude Opus 5.5", model.GetProperty("name").GetString());
        Assert.True(model.GetProperty("supportsUltraMode").GetBoolean());
    }

    [Fact]
    public async Task GetModels_UnknownId_Returns404ProblemDetails()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(ModelsRoute(Guid.NewGuid()));

        await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound, "Not Found");
    }

    [Fact]
    public async Task GetModels_ProviderFailure_Returns502WithSafeDetail()
    {
        using var factory = new GatewayApiFactory();
        var provider = factory.AddProvider("primary");
        provider.ListModelsAsync(Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("Anthropic gateway returned 401 (Unauthorized)", HttpStatusCode.Unauthorized));
        var configuration = Store(factory);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(ModelsRoute(configuration.Id));

        var detail = await AssertProblemDetailsAsync(response, HttpStatusCode.BadGateway, "Bad Gateway");
        Assert.Equal("Anthropic gateway returned 401 (Unauthorized)", detail);
        Assert.DoesNotContain(Secret, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetStatus_RejectedCredentials_ReturnsUnreachableWithDetail()
    {
        using var factory = new GatewayApiFactory();
        var provider = factory.AddProvider("primary");
        provider.ListModelsAsync(StoredCredentials, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("Anthropic gateway returned 401 (Unauthorized)", HttpStatusCode.Unauthorized));
        var configuration = Store(factory);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"/api/gateway-configurations/{configuration.Id}/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("unreachable", body.RootElement.GetProperty("status").GetString());
        Assert.Equal("HTTP 401: credentials rejected", body.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task UnreadableStoredCredentials_Returns500NamingGatewayAndLogsErrorOnce()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        var id = Guid.NewGuid();
        factory.Repository.GetByIdAsync(id, Arg.Any<CancellationToken>())
            .ThrowsAsync(new GatewayCredentialsUnreadableException(
                id,
                "the payload does not unprotect with the current key ring",
                new InvalidOperationException($"CfDJ8 encrypted-blob {Secret}")));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(ModelsRoute(id));

        var detail = await AssertProblemDetailsAsync(response, HttpStatusCode.InternalServerError, "Internal Server Error");
        Assert.Contains(id.ToString(), detail);
        Assert.Contains("cannot be decrypted with the current Data Protection key ring", detail);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Secret, raw);
        Assert.DoesNotContain("CfDJ8", raw);
        var error = Assert.Single(factory.Logs.Entries, entry => entry.Level >= LogLevel.Error);
        Assert.IsType<GatewayCredentialsUnreadableException>(error.Exception);
        Assert.Contains(id.ToString(), error.Message);
    }

    private static async Task<string> AssertProblemDetailsAsync(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        Assert.Equal(status, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal((int)status, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, body.RootElement.GetProperty("title").GetString());
        var detail = body.RootElement.GetProperty("detail").GetString();
        Assert.False(string.IsNullOrWhiteSpace(detail));
        return detail!;
    }

    private sealed class TestProviderException(string message, HttpStatusCode? statusCode = null)
        : GatewayProviderException(message, statusCode);
}
