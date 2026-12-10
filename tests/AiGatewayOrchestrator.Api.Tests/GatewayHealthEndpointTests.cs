using System.Net;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>The gateway <c>health</c> object, its reset endpoint and the <c>down</c> routing status.</summary>
public sealed class GatewayHealthEndpointTests
{
    private const string Route = "/api/gateway-configurations";

    private static readonly string[] HealthProperties =
        ["state", "downUntil", "consecutiveFailures", "tripCount", "maxTrips", "lastFailureAt", "lastFailureReason", "lastSuccessAt"];

    private static GatewayConfiguration Store(GatewayApiFactory factory)
    {
        factory.AddProvider("api-key");
        var configuration = GatewayApiFactory.CreateConfiguration("api-key", 1, "m", new Dictionary<string, string> { ["apiKey"] = "health-secret" });
        factory.Repository.GetByIdAsync(configuration.Id, Arg.Any<CancellationToken>()).Returns(configuration);
        factory.UseConfigurations(configuration);
        return configuration;
    }

    private static void MarkDown(GatewayApiFactory factory, GatewayConfiguration configuration) =>
        factory.Health.Put(GatewayHealth.Rehydrate(
            configuration.Id, 0, 2, DateTimeOffset.UtcNow.AddMinutes(5), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "HTTP 529", null, 0, 0));

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"expected {(int)expected}, got {(int)response.StatusCode}: {raw}");
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    [Fact]
    public async Task GetById_HealthyGateway_ReportsStateUp_WithMaxTrips()
    {
        using var factory = new GatewayApiFactory();
        var configuration = Store(factory);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}/{configuration.Id}");

        var health = (await ReadJsonAsync(response)).GetProperty("health");
        Assert.Equal(HealthProperties, health.EnumerateObject().Select(property => property.Name));
        Assert.Equal("up", health.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, health.GetProperty("downUntil").ValueKind);
        Assert.Equal(3, health.GetProperty("maxTrips").GetInt32());
    }

    [Fact]
    public async Task GetAll_DownGateway_ReportsDownUntilAndTrips()
    {
        using var factory = new GatewayApiFactory();
        var configuration = Store(factory);
        MarkDown(factory, configuration);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(Route);

        var health = (await ReadJsonAsync(response))[0].GetProperty("health");
        Assert.Equal("down", health.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.String, health.GetProperty("downUntil").ValueKind);
        Assert.Equal(2, health.GetProperty("tripCount").GetInt32());
        Assert.Equal("HTTP 529", health.GetProperty("lastFailureReason").GetString());
    }

    [Fact]
    public async Task MaxTrips_FollowsTheConfiguredCooldowns()
    {
        using var factory = new GatewayApiFactory(settings: new Dictionary<string, string> { ["Gateways:Health:Cooldowns"] = "00:00:30,00:02:00" });
        var configuration = Store(factory);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}/{configuration.Id}");

        Assert.Equal(2, (await ReadJsonAsync(response)).GetProperty("health").GetProperty("maxTrips").GetInt32());
    }

    [Fact]
    public async Task ResetHealth_Returns204_AndBringsTheGatewayBackUp()
    {
        using var factory = new GatewayApiFactory();
        var configuration = Store(factory);
        MarkDown(factory, configuration);
        using var client = factory.CreateAuthenticatedClient();

        using var reset = await client.PostAsync($"{Route}/{configuration.Id}/health/reset", content: null);
        using var after = await client.GetAsync($"{Route}/{configuration.Id}");

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.False(factory.Health.Has(configuration.Id));
        Assert.Equal("up", (await ReadJsonAsync(after)).GetProperty("health").GetProperty("state").GetString());
    }

    [Fact]
    public async Task ResetHealth_UnknownGateway_Returns404()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync($"{Route}/{Guid.NewGuid()}/health/reset", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ResetHealth_WithoutCredentials_Returns401()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsync($"{Route}/{Guid.NewGuid()}/health/reset", content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Status_DownGateway_ReportsDownWithoutProbing()
    {
        using var factory = new GatewayApiFactory();
        var configuration = Store(factory);
        MarkDown(factory, configuration);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}/{configuration.Id}/status");

        var status = await ReadJsonAsync(response);
        Assert.Equal("down", status.GetProperty("status").GetString());
        Assert.StartsWith("marked down until ", status.GetProperty("detail").GetString());
        Assert.EndsWith("(trip 2 of 3): HTTP 529", status.GetProperty("detail").GetString());
    }
}
