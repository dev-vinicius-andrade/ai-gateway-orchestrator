using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class ModelCatalogEndpointTests
{
    private const string Route = "/api/models/catalog";
    private const string Secret = "sk-stored-secret-value";

    private static readonly IReadOnlyDictionary<string, string> StoredCredentials =
        new Dictionary<string, string> { ["baseUrl"] = "https://ghost.example", ["apiKey"] = Secret };

    private static GatewayApiFactory CreateFactory(out GatewayConfiguration working, out GatewayConfiguration failing)
    {
        var factory = new GatewayApiFactory();
        var subscription = factory.AddProvider("anthropic-subscription");
        subscription.ListModelsAsync(null, Arg.Any<CancellationToken>())
            .Returns([new ModelInfo("claude-fable-5-2", "Claude Fable 5.2", true)]);
        var apiKey = factory.AddProvider("api-key");
        working = GatewayApiFactory.CreateConfiguration("api-key", 1, "m", StoredCredentials);
        failing = GatewayApiFactory.CreateConfiguration("api-key", 2, "m", new Dictionary<string, string> { ["apiKey"] = "other" });
        var subscriptionGateway = GatewayApiFactory.CreateConfiguration("anthropic-subscription", 3, "m", new Dictionary<string, string> { ["oauthAccessToken"] = Secret });
        factory.UseConfigurations(working, failing, subscriptionGateway);
        apiKey.ListModelsAsync(working.Credentials, Arg.Any<CancellationToken>())
            .Returns([new ModelInfo("claude-fable-5.2", "claude-fable-5.2", true)]);
        apiKey.ListModelsAsync(failing.Credentials, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("API key gateway returned 401 (Unauthorized)", HttpStatusCode.Unauthorized));
        return factory;
    }

    [Fact]
    public async Task GetCatalog_Returns200WithGatewayGroupsThenBuiltIn()
    {
        using var factory = CreateFactory(out var working, out var failing);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Secret, raw);
        using var body = JsonDocument.Parse(raw);
        Assert.True(body.RootElement.TryGetProperty("fetchedAt", out _));
        var groups = body.RootElement.GetProperty("groups").EnumerateArray().ToList();
        Assert.Equal(3, groups.Count);

        Assert.Equal("gateway", groups[0].GetProperty("source").GetString());
        Assert.Equal(working.Id, groups[0].GetProperty("gatewayId").GetGuid());
        Assert.Equal(working.Name, groups[0].GetProperty("gatewayName").GetString());
        Assert.Equal("api-key", groups[0].GetProperty("providerType").GetString());
        Assert.Equal(JsonValueKind.Null, groups[0].GetProperty("error").ValueKind);
        var model = Assert.Single(groups[0].GetProperty("models").EnumerateArray());
        Assert.Equal("claude-fable-5.2", model.GetProperty("id").GetString());
        Assert.Equal("claude-fable-5.2", model.GetProperty("name").GetString());
        Assert.True(model.GetProperty("supportsUltraMode").GetBoolean());

        Assert.Equal(failing.Id, groups[1].GetProperty("gatewayId").GetGuid());
        Assert.Equal("API key gateway returned 401 (Unauthorized)", groups[1].GetProperty("error").GetString());
        Assert.Empty(groups[1].GetProperty("models").EnumerateArray());

        Assert.Equal("built-in", groups[2].GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, groups[2].GetProperty("gatewayId").ValueKind);
        Assert.Equal(JsonValueKind.Null, groups[2].GetProperty("gatewayName").ValueKind);
        Assert.Equal("anthropic-subscription", groups[2].GetProperty("providerType").GetString());
        Assert.Equal("claude-fable-5-2", Assert.Single(groups[2].GetProperty("models").EnumerateArray()).GetProperty("id").GetString());
    }

    [Fact]
    public async Task GetCatalog_DoesNotCollideWithProviderTypeRoute()
    {
        using var factory = CreateFactory(out _, out _);
        using var client = factory.CreateAuthenticatedClient();

        using var catalog = await client.GetAsync(Route);
        using var byProvider = await client.GetAsync("/api/models/anthropic-subscription");

        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        using var catalogBody = JsonDocument.Parse(await catalog.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Object, catalogBody.RootElement.ValueKind);
        Assert.Equal(HttpStatusCode.OK, byProvider.StatusCode);
        using var providerBody = JsonDocument.Parse(await byProvider.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Array, providerBody.RootElement.ValueKind);
    }

    [Fact]
    public async Task GetCatalog_IsCachedUntilRefreshRequested()
    {
        using var factory = CreateFactory(out _, out _);
        using var client = factory.CreateAuthenticatedClient();

        (await client.GetAsync(Route)).Dispose();
        (await client.GetAsync(Route)).Dispose();
        await factory.Repository.Received(1).GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>());

        using var refreshed = await client.GetAsync($"{Route}?refresh=true");

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        await factory.Repository.Received(2).GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCatalog_AfterGatewayIsCreated_IsRebuilt()
    {
        using var factory = CreateFactory(out _, out _);
        factory.Repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
        using var client = factory.CreateAuthenticatedClient();
        (await client.GetAsync(Route)).Dispose();

        using var created = await client.PostAsJsonAsync("/api/gateway-configurations", new
        {
            name = "new",
            providerType = "api-key",
            priority = 4,
            modelId = "m",
            credentials = new Dictionary<string, string>(),
        });
        (await client.GetAsync(Route)).Dispose();

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        await factory.Repository.Received(2).GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCatalog_WithoutApiKey_Returns401()
    {
        using var factory = CreateFactory(out _, out _);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed class TestProviderException(string message, HttpStatusCode? statusCode = null)
        : GatewayProviderException(message, statusCode);
}
