using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>
/// The per-gateway switch (<c>enabled</c>, PATCH .../enabled) and the server-side provider type
/// filter (<c>Gateways:EnabledProviderTypes</c>, GET /api/provider-types, <c>providerTypeEnabled</c>).
/// </summary>
public sealed class GatewayEnablementEndpointTests
{
    private const string Route = "/api/gateway-configurations";
    private const string EnabledProviderTypesKey = "Gateways:EnabledProviderTypes";
    private const string Secret = "enablement-secret-credential";

    private static readonly IReadOnlyDictionary<string, string> Credentials =
        new Dictionary<string, string> { ["apiKey"] = Secret };

    private static GatewayApiFactory FactoryWithEnabledTypes(string enabledProviderTypes) =>
        new(settings: new Dictionary<string, string> { [EnabledProviderTypesKey] = enabledProviderTypes });

    private static void RegisterAllProviderTypes(GatewayApiFactory factory)
    {
        factory.AddProvider("api-key");
        factory.AddProvider("anthropic-api-key");
        factory.AddProvider("anthropic-subscription");
    }

    private static GatewayConfiguration Store(GatewayApiFactory factory, string providerType, int priority = 1)
    {
        var configuration = GatewayApiFactory.CreateConfiguration(providerType, priority, "m", Credentials);
        factory.Repository.GetByIdAsync(configuration.Id, Arg.Any<CancellationToken>()).Returns(configuration);
        return configuration;
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"expected {(int)expected}, got {(int)response.StatusCode}: {raw}");
        Assert.DoesNotContain(Secret, raw);
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    // ---- PATCH /api/gateway-configurations/{id}/enabled -----------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Patch_Enabled_Returns200WithTheUpdatedConfiguration_AndSaves(bool enabled)
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("api-key");
        var configuration = Store(factory, "api-key");
        if (enabled)
            configuration.Disable();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PatchAsJsonAsync($"{Route}/{configuration.Id}/enabled", new { enabled });

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal(configuration.Id, body.GetProperty("id").GetGuid());
        Assert.Equal(enabled, body.GetProperty("enabled").GetBoolean());
        Assert.True(body.GetProperty("providerTypeEnabled").GetBoolean());
        Assert.Equal("m", body.GetProperty("modelId").GetString());
        await factory.Repository.Received(1).UpdateAsync(
            Arg.Is<GatewayConfiguration>(c => c.Id == configuration.Id && c.Enabled == enabled), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"enabled":null}""")]
    [InlineData("""{"enabled":"no"}""")]
    [InlineData("")]
    public async Task Patch_MissingOrInvalidEnabled_Returns400AndDoesNotSave(string json)
    {
        using var factory = new GatewayApiFactory();
        var configuration = Store(factory, "api-key");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PatchAsync($"{Route}/{configuration.Id}/enabled", Json(json));

        var body = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(400, body.GetProperty("status").GetInt32());
        await factory.Repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task Patch_UnknownId_Returns404ProblemDetails()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PatchAsJsonAsync($"{Route}/{Guid.CreateVersion7()}/enabled", new { enabled = false });

        var body = await ReadJsonAsync(response, HttpStatusCode.NotFound);
        Assert.Equal(404, body.GetProperty("status").GetInt32());
        await factory.Repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    // ---- create / update / read -------------------------------------------------------------

    [Fact]
    public async Task Post_WithoutEnabled_CreatesAnEnabledGateway()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("api-key");
        factory.Repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, new { name = "gw", providerType = "api-key", priority = 1, modelId = "m" });

        var body = await ReadJsonAsync(response, HttpStatusCode.Created);
        Assert.True(body.GetProperty("enabled").GetBoolean());
        Assert.True(body.GetProperty("providerTypeEnabled").GetBoolean());
    }

    [Fact]
    public async Task Post_EnabledFalse_CreatesADisabledGateway()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("api-key");
        factory.Repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, new { name = "gw", providerType = "api-key", priority = 1, modelId = "m", enabled = false });

        var body = await ReadJsonAsync(response, HttpStatusCode.Created);
        Assert.False(body.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task Put_WithoutEnabled_KeepsTheStoredSwitch()
    {
        using var factory = new GatewayApiFactory();
        var configuration = Store(factory, "api-key");
        configuration.Disable();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PutAsJsonAsync($"{Route}/{configuration.Id}", new { name = "renamed" });

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.False(body.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task Get_DisabledProviderType_IsReportedThroughProviderTypeEnabled()
    {
        using var factory = FactoryWithEnabledTypes("api-key");
        RegisterAllProviderTypes(factory);
        factory.UseConfigurations(
            GatewayApiFactory.CreateConfiguration("api-key", 1, "m", Credentials),
            GatewayApiFactory.CreateConfiguration("anthropic-subscription", 2, "m", Credentials));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(Route);

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        var items = body.EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.True(items[0].GetProperty("providerTypeEnabled").GetBoolean());
        Assert.False(items[1].GetProperty("providerTypeEnabled").GetBoolean());
        Assert.All(items, item => Assert.True(item.GetProperty("enabled").GetBoolean()));
    }

    // ---- GET /api/provider-types --------------------------------------------------------------

    [Fact]
    public async Task GetProviderTypes_Unset_ListsEveryRegisteredTypeEnabledInStableOrder()
    {
        using var factory = new GatewayApiFactory();
        RegisterAllProviderTypes(factory);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync("/api/provider-types");

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal(
            """[{"providerType":"anthropic-subscription","enabled":true,"credentials":[]},{"providerType":"anthropic-api-key","enabled":true,"credentials":[]},{"providerType":"api-key","enabled":true,"credentials":[]}]""",
            body.GetRawText());
    }

    [Fact]
    public async Task GetProviderTypes_WithSetting_FlagsTheDisabledTypes()
    {
        using var factory = FactoryWithEnabledTypes(" Anthropic-API-Key , api-key ");
        RegisterAllProviderTypes(factory);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync("/api/provider-types");

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal(
            """[{"providerType":"anthropic-subscription","enabled":false,"credentials":[]},{"providerType":"anthropic-api-key","enabled":true,"credentials":[]},{"providerType":"api-key","enabled":true,"credentials":[]}]""",
            body.GetRawText());
    }

    [Fact]
    public void Startup_UnknownProviderTypeInSetting_FailsListingTheKnownTypes()
    {
        using var factory = FactoryWithEnabledTypes("api-key,typo-provider");
        RegisterAllProviderTypes(factory);

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var message = Flatten(ex);
        Assert.Contains("'typo-provider'", message);
        Assert.Contains("'anthropic-subscription', 'anthropic-api-key', 'api-key'", message);
    }

    private static string Flatten(Exception exception) =>
        exception.InnerException is null ? exception.Message : $"{exception.Message} {Flatten(exception.InnerException)}";

    // ---- inactive gateways in routing, status and the relay --------------------------------

    [Fact]
    public async Task Status_TurnedOffGateway_ReturnsDisabledWithoutProbing()
    {
        using var factory = new GatewayApiFactory();
        var provider = factory.AddProvider("api-key");
        var configuration = Store(factory, "api-key");
        configuration.Disable();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}/{configuration.Id}/status");

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal("disabled", body.GetProperty("status").GetString());
        Assert.Equal("turned off for this gateway", body.GetProperty("detail").GetString());
        await provider.DidNotReceiveWithAnyArgs().ListModelsAsync(default, default);
    }

    [Fact]
    public async Task Status_DisabledProviderType_ReturnsDisabledWithTheTypeReason()
    {
        using var factory = FactoryWithEnabledTypes("api-key");
        RegisterAllProviderTypes(factory);
        var configuration = Store(factory, "anthropic-subscription");
        configuration.Disable();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}/{configuration.Id}/status");

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal("disabled", body.GetProperty("status").GetString());
        Assert.Equal("provider type anthropic-subscription is disabled in the server configuration", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Prompt_OnlyInactiveGateways_Returns503NamingTheDisabledGateways()
    {
        using var factory = FactoryWithEnabledTypes("api-key");
        RegisterAllProviderTypes(factory);
        var turnedOff = GatewayApiFactory.CreateConfiguration("api-key", 1, "m", Credentials);
        turnedOff.Disable();
        factory.UseConfigurations(turnedOff, GatewayApiFactory.CreateConfiguration("anthropic-subscription", 2, "m", Credentials));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/prompts", new { messages = new[] { new { role = "user", content = "hi" } } });

        var body = await ReadJsonAsync(response, HttpStatusCode.ServiceUnavailable);
        Assert.Equal("No active gateway: 2 gateways are disabled.", body.GetProperty("detail").GetString());
        Assert.Empty(factory.History.Entries);
    }

    [Fact]
    public async Task Prompt_SkipsTheTurnedOffGateway()
    {
        using var factory = new GatewayApiFactory();
        var skipped = factory.AddProvider("anthropic-subscription");
        factory.AddProvider("api-key").RespondsWith(_ => new GatewayResponse("answer", "m", 3));
        var turnedOff = GatewayApiFactory.CreateConfiguration("anthropic-subscription", 1, "m", Credentials);
        turnedOff.Disable();
        factory.UseConfigurations(turnedOff, GatewayApiFactory.CreateConfiguration("api-key", 2, "m", Credentials));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/prompts", new { messages = new[] { new { role = "user", content = "hi" } } });

        await ReadJsonAsync(response, HttpStatusCode.OK);
        await skipped.DidNotReceiveWithAnyArgs().SendPromptAsync(default!, default);
        var entry = Assert.Single(factory.History.Entries);
        Assert.Equal(["config-api-key"], entry.Attempts.Select(attempt => attempt.GatewayName));
    }

    [Fact]
    public async Task Messages_OnlyTurnedOffAnthropicGateway_Returns503ApiErrorNamingIt()
    {
        using var factory = new GatewayApiFactory();
        var turnedOff = GatewayApiFactory.CreateConfiguration("anthropic-subscription", 1, "m", new Dictionary<string, string> { ["oauthAccessToken"] = Secret });
        turnedOff.Disable();
        factory.UseConfigurations(turnedOff);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("x-api-key", GatewayApiFactory.TestApiKey);
        client.DefaultRequestHeaders.TryAddWithoutValidation("anthropic-version", "2023-06-01");

        using var response = await client.PostAsync(
            "/v1/messages",
            Json("""{"model":"m","max_tokens":16,"stream":false,"messages":[{"role":"user","content":"hi"}]}"""));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var error = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("api_error", (string?)error["error"]!["type"]);
        Assert.StartsWith("No active Anthropic gateway: 1 Anthropic gateway is disabled.", (string?)error["error"]!["message"]);
    }
}
