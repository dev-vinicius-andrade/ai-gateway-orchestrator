using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class GatewayConfigurationsEndpointTests
{
    private const string Route = "/api/gateway-configurations";

    private static readonly IReadOnlyDictionary<string, string> Credentials =
        new Dictionary<string, string> { ["apiKey"] = "k" };

    public static TheoryData<string, string> InvalidCreateBodies => new()
    {
        { "missing name", """{"providerType":"primary","priority":1,"modelId":"m","credentials":{}}""" },
        { "blank name", """{"name":"   ","providerType":"primary","priority":1,"modelId":"m","credentials":{}}""" },
        { "missing providerType", """{"name":"a","priority":1,"modelId":"m","credentials":{}}""" },
        { "missing modelId", """{"name":"a","providerType":"primary","priority":1,"credentials":{}}""" },
        { "name too long", CreateJson(name: new string('n', GatewayConfiguration.MaxNameLength + 1)) },
        { "providerType too long", CreateJson(providerType: new string('p', GatewayConfiguration.MaxProviderTypeLength + 1)) },
        { "modelId too long", CreateJson(modelId: new string('m', GatewayConfiguration.MaxModelIdLength + 1)) },
    };

    [Theory]
    [MemberData(nameof(InvalidCreateBodies))]
    public async Task Post_InvalidRequiredText_Returns400ProblemDetails_AndDoesNotSave(string label, string json)
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync(Route, Json(json));

        await AssertProblemDetailsAsync(response, HttpStatusCode.BadRequest, label);
        await factory.Repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Post_UnsupportedProviderType_Returns400ListingSupportedTypes_AndDoesNotSave()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("api-key");
        factory.AddProvider("anthropic-subscription");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, CreateBody(providerType: "typo-provider"));

        using var body = await AssertProblemDetailsAsync(response, HttpStatusCode.BadRequest);
        var detail = body.RootElement.GetProperty("detail").GetString();
        Assert.Contains("'typo-provider'", detail);
        Assert.Contains("anthropic-subscription, api-key", detail);
        await factory.Repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Post_SupportedProviderType_Returns201()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        factory.Repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, CreateBody(providerType: "primary"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Post_WithFallbackModelIds_Returns201WithThemInOrder()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        factory.Repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync(
            Route,
            Json("""{"name":"gw","providerType":"primary","priority":1,"modelId":"m","fallbackModelIds":[" f1 ","f2"],"credentials":{}}"""));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(["f1", "f2"], body.RootElement.GetProperty("fallbackModelIds").EnumerateArray().Select(model => model.GetString()));
    }

    [Theory]
    [InlineData("""{"name":"gw","providerType":"primary","priority":1,"modelId":"m","fallbackModelIds":["M"],"credentials":{}}""")]
    [InlineData("""{"name":"gw","providerType":"primary","priority":1,"modelId":"m","fallbackModelIds":["a","a"],"credentials":{}}""")]
    [InlineData("""{"name":"gw","providerType":"primary","priority":1,"modelId":"m","fallbackModelIds":["  "],"credentials":{}}""")]
    public async Task Post_InvalidFallbackModelIds_Returns400ProblemDetails_AndDoesNotSave(string json)
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync(Route, Json(json));

        await AssertProblemDetailsAsync(response, HttpStatusCode.BadRequest, json);
        await factory.Repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Put_EmptyFallbackModelIds_ClearsThem_AndOmittedKeepsThem()
    {
        using var factory = new GatewayApiFactory();
        var configuration = StoredConfiguration(factory, "gw");
        configuration.UpdateFallbackModels(["f1"]);
        using var client = factory.CreateAuthenticatedClient();

        using var kept = await client.PutAsync($"{Route}/{configuration.Id}", Json("""{"name":"renamed"}"""));
        using var keptBody = JsonDocument.Parse(await kept.Content.ReadAsStringAsync());
        using var cleared = await client.PutAsync($"{Route}/{configuration.Id}", Json("""{"fallbackModelIds":[]}"""));
        using var clearedBody = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync());

        Assert.Equal(["f1"], keptBody.RootElement.GetProperty("fallbackModelIds").EnumerateArray().Select(model => model.GetString()));
        Assert.Equal(0, clearedBody.RootElement.GetProperty("fallbackModelIds").GetArrayLength());
    }

    [Fact]
    public async Task Post_WithModelMappings_Returns201WithThemInOrder()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        factory.Repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync(
            Route,
            Json("""{"name":"gw","providerType":"primary","priority":1,"modelId":"m","modelMappings":[{"match":" haiku ","modelId":"small"},{"match":"opus","modelId":"m"}],"credentials":{}}"""));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            """[{"match":"haiku","modelId":"small"},{"match":"opus","modelId":"m"}]""",
            body.RootElement.GetProperty("modelMappings").GetRawText());
    }

    [Theory]
    [InlineData("""[{"match":"  ","modelId":"small"}]""")]
    [InlineData("""[{"match":"haiku"}]""")]
    [InlineData("""[{"match":"haiku","modelId":"a"},{"match":"HAIKU","modelId":"b"}]""")]
    [InlineData("[null]")]
    public async Task Post_InvalidModelMappings_Returns400ProblemDetails_AndDoesNotSave(string mappings)
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary");
        using var client = factory.CreateAuthenticatedClient();
        var json = $$$"""{"name":"gw","providerType":"primary","priority":1,"modelId":"m","modelMappings":{{{mappings}}},"credentials":{}}""";

        using var response = await client.PostAsync(Route, Json(json));

        await AssertProblemDetailsAsync(response, HttpStatusCode.BadRequest, json);
        await factory.Repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Put_EmptyModelMappings_ClearsThem_AndOmittedKeepsThem()
    {
        using var factory = new GatewayApiFactory();
        var configuration = StoredConfiguration(factory, "gw");
        configuration.UpdateModelMappings([new("haiku", "small")]);
        using var client = factory.CreateAuthenticatedClient();

        using var kept = await client.PutAsync($"{Route}/{configuration.Id}", Json("""{"name":"renamed"}"""));
        using var keptBody = JsonDocument.Parse(await kept.Content.ReadAsStringAsync());
        using var cleared = await client.PutAsync($"{Route}/{configuration.Id}", Json("""{"modelMappings":[]}"""));
        using var clearedBody = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync());

        Assert.Equal(1, keptBody.RootElement.GetProperty("modelMappings").GetArrayLength());
        Assert.Equal(0, clearedBody.RootElement.GetProperty("modelMappings").GetArrayLength());
    }

    [Fact]
    public async Task Put_ModelIdAlreadyAFallback_Returns400_UnlessTheFallbacksChangeToo()
    {
        using var factory = new GatewayApiFactory();
        var configuration = StoredConfiguration(factory, "gw");
        configuration.UpdateFallbackModels(["f1"]);
        using var client = factory.CreateAuthenticatedClient();

        using var refused = await client.PutAsync($"{Route}/{configuration.Id}", Json("""{"modelId":"f1"}"""));
        using var promoted = await client.PutAsync($"{Route}/{configuration.Id}", Json("""{"modelId":"f1","fallbackModelIds":["m"]}"""));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(HttpStatusCode.OK, promoted.StatusCode);
        Assert.Equal(["f1", "m"], configuration.Models);
    }

    [Fact]
    public async Task Put_Name_RenamesConfiguration()
    {
        using var factory = new GatewayApiFactory();
        var configuration = StoredConfiguration(factory, "old-name");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PutAsJsonAsync($"{Route}/{configuration.Id}", new { name = "new-name" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("new-name", body.RootElement.GetProperty("name").GetString());
        await factory.Repository.Received(1).UpdateAsync(
            Arg.Is<GatewayConfiguration>(c => c.Name == "new-name"), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("""{"name":"  "}""")]
    [InlineData("""{"name":""}""")]
    [InlineData("""{"modelId":"  "}""")]
    [InlineData("""{"modelId":""}""")]
    public async Task Put_BlankText_Returns400ProblemDetails_AndDoesNotSave(string json)
    {
        using var factory = new GatewayApiFactory();
        var configuration = StoredConfiguration(factory, "old-name");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PutAsync($"{Route}/{configuration.Id}", Json(json));

        await AssertProblemDetailsAsync(response, HttpStatusCode.BadRequest, json);
        await factory.Repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Theory]
    [InlineData("/api/gateway-configurations/not-a-guid")]
    [InlineData("/api/gateway-configurations/not-a-guid/status")]
    [InlineData("/api/gateway-configurations/not-a-guid/models")]
    [InlineData("/api/gateway-configurations/123")]
    [InlineData("/api/does-not-exist")]
    public async Task Get_UnmatchedRoute_Returns404ProblemDetails(string path)
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(path);

        await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound, path);
    }

    [Fact]
    public async Task WrongMethod_Returns405ProblemDetails()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.DeleteAsync("/api/prompts");

        await AssertProblemDetailsAsync(response, HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task UnmatchedRoute_WithoutApiKey_KeepsTheChallengeBody()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/gateway-configurations/not-a-guid");

        using var body = await AssertProblemDetailsAsync(response, HttpStatusCode.Unauthorized);
        Assert.Contains("X-Api-Key", body.RootElement.GetProperty("detail").GetString());
    }

    private static GatewayConfiguration StoredConfiguration(GatewayApiFactory factory, string name)
    {
        var configuration = GatewayConfiguration.Create(
            name, "primary", AiGatewayOrchestrator.Domain.ValueObjects.Priority.From(1), "m",
            AiGatewayOrchestrator.Domain.ValueObjects.EffortLevel.Medium, ultraMode: false, Credentials);
        factory.Repository.GetByIdAsync(configuration.Id, Arg.Any<CancellationToken>()).Returns(configuration);
        return configuration;
    }

    private static object CreateBody(string providerType) => new
    {
        name = "gw",
        providerType,
        priority = 1,
        modelId = "m",
        effortLevel = "medium",
        ultraMode = false,
        credentials = new Dictionary<string, string>(),
    };

    private static string CreateJson(string name = "a", string providerType = "primary", string modelId = "m") =>
        JsonSerializer.Serialize(new { name, providerType, priority = 1, modelId, credentials = new Dictionary<string, string>() });

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task<JsonDocument> AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expected,
        string label = "")
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"[{label}] expected {(int)expected}, got {(int)response.StatusCode}: {raw}");
        var body = JsonDocument.Parse(raw);
        Assert.Equal((int)expected, body.RootElement.GetProperty("status").GetInt32());
        Assert.DoesNotContain("   at ", raw);
        return body;
    }
}
