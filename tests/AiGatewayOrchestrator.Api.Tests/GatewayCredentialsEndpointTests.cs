using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>
/// Credential schema on GET /api/provider-types, required keys and per-key credential updates on
/// POST/PUT /api/gateway-configurations, credentialKeys/baseUrl in responses, and
/// POST /api/models/{providerType}/preview.
/// </summary>
public sealed class GatewayCredentialsEndpointTests
{
    private const string Route = "/api/gateway-configurations";
    private const string Secret = "sk-endpoint-secret-987";

    private static readonly CredentialField[] ApiKeyFields =
    [
        new("baseUrl", Required: true, Secret: false, "https://api.openai.com", "Base URL of the OpenAI-compatible service, without /v1."),
        new("apiKey", Required: true, Secret: true, "sk-...", "API key of that service."),
    ];

    private static readonly CredentialField[] SubscriptionFields =
    [
        new("oauthAccessToken", Required: true, Secret: true, "sk-ant-oat01-...", "Token printed by `claude setup-token`."),
    ];

    private static IGatewayProvider AddProvider(GatewayApiFactory factory, string providerType, IReadOnlyList<CredentialField> fields)
    {
        var provider = factory.AddProvider(providerType);
        provider.CredentialFields.Returns(fields);
        return provider;
    }

    private static GatewayConfiguration Store(GatewayApiFactory factory, string providerType, IReadOnlyDictionary<string, string> credentials)
    {
        var configuration = GatewayApiFactory.CreateConfiguration(providerType, 1, "m", credentials);
        factory.Repository.GetByIdAsync(configuration.Id, Arg.Any<CancellationToken>()).Returns(configuration);
        return configuration;
    }

    private static Dictionary<string, string> ApiKeyCredentials() =>
        new() { ["apiKey"] = Secret, ["baseUrl"] = "https://gw.example", ["extra"] = "x" };

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"expected {(int)expected}, got {(int)response.StatusCode}: {raw}");
        Assert.DoesNotContain(Secret, raw);
        return JsonDocument.Parse(raw).RootElement.Clone();
    }

    private static async Task<string> ReadProblemDetailAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await ReadJsonAsync(response, expected);
        Assert.Equal((int)expected, body.GetProperty("status").GetInt32());
        return body.GetProperty("detail").GetString()!;
    }

    // ---- GET /api/provider-types ------------------------------------------------------------

    [Fact]
    public async Task GetProviderTypes_ListsEachTypesCredentialFieldsInOrder()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "api-key", ApiKeyFields);
        AddProvider(factory, "anthropic-subscription", SubscriptionFields);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync("/api/provider-types");

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal(
            """{"providerType":"anthropic-subscription","enabled":true,"credentials":[{"key":"oauthAccessToken","required":true,"secret":true,"example":"sk-ant-oat01-...","description":"Token printed by `claude setup-token`."}]}""",
            body[0].GetRawText());
        var apiKey = body[1];
        Assert.Equal("api-key", apiKey.GetProperty("providerType").GetString());
        Assert.Equal(["baseUrl", "apiKey"], apiKey.GetProperty("credentials").EnumerateArray().Select(field => field.GetProperty("key").GetString()));
        Assert.False(apiKey.GetProperty("credentials")[0].GetProperty("secret").GetBoolean());
        Assert.True(apiKey.GetProperty("credentials")[1].GetProperty("secret").GetBoolean());
    }

    // ---- POST / PUT /api/gateway-configurations ---------------------------------------------

    [Fact]
    public async Task Post_MissingRequiredCredential_Returns400_AndDoesNotSave()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "api-key", ApiKeyFields);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, new
        {
            name = "gw", providerType = "api-key", priority = 1, modelId = "m",
            credentials = new Dictionary<string, string> { ["baseUrl"] = "https://gw.example", ["apiKey"] = " " },
        });

        Assert.Equal(
            "Missing required credential 'apiKey' for provider type 'api-key'.",
            await ReadProblemDetailAsync(response, HttpStatusCode.BadRequest));
        await factory.Repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Post_Created_ReturnsCredentialKeysAndBaseUrlButNoSecret()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "api-key", ApiKeyFields);
        factory.Repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(Route, new
        {
            name = "gw", providerType = "api-key", priority = 1, modelId = "m", credentials = ApiKeyCredentials(),
        });

        var body = await ReadJsonAsync(response, HttpStatusCode.Created);
        Assert.Equal(["baseUrl", "apiKey", "extra"], body.GetProperty("credentialKeys").EnumerateArray().Select(key => key.GetString()));
        Assert.Equal("https://gw.example", body.GetProperty("baseUrl").GetString());
    }

    [Fact]
    public async Task Put_BlankKeeps_ValueReplaces_RemoveDeletes()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "api-key", ApiKeyFields);
        var configuration = Store(factory, "api-key", ApiKeyCredentials());
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PutAsJsonAsync($"{Route}/{configuration.Id}", new
        {
            credentials = new Dictionary<string, string> { ["apiKey"] = "", ["baseUrl"] = "https://new.example" },
            removeCredentialKeys = new[] { "extra" },
        });

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal(["baseUrl", "apiKey"], body.GetProperty("credentialKeys").EnumerateArray().Select(key => key.GetString()));
        Assert.Equal("https://new.example", body.GetProperty("baseUrl").GetString());
        Assert.Equal(Secret, configuration.Credentials["apiKey"]);
        await factory.Repository.Received(1).UpdateAsync(configuration, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Put_RemovingARequiredKey_Returns400_AndDoesNotSave()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "api-key", ApiKeyFields);
        var configuration = Store(factory, "api-key", ApiKeyCredentials());
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PutAsJsonAsync($"{Route}/{configuration.Id}", new { removeCredentialKeys = new[] { "baseUrl" } });

        Assert.Equal(
            "Missing required credential 'baseUrl' for provider type 'api-key'.",
            await ReadProblemDetailAsync(response, HttpStatusCode.BadRequest));
        await factory.Repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task Get_GatewayWithoutBaseUrl_ReturnsNullBaseUrl()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "anthropic-subscription", SubscriptionFields);
        var configuration = Store(factory, "anthropic-subscription", new Dictionary<string, string> { ["oauthAccessToken"] = Secret });
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}/{configuration.Id}");

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("baseUrl").ValueKind);
        Assert.Equal(["oauthAccessToken"], body.GetProperty("credentialKeys").EnumerateArray().Select(key => key.GetString()));
    }

    // ---- POST /api/models/{providerType}/preview --------------------------------------------

    [Fact]
    public async Task Preview_CreateMode_Returns200WithModels()
    {
        using var factory = new GatewayApiFactory();
        var provider = AddProvider(factory, "api-key", ApiKeyFields);
        provider.ListModelsAsync(Arg.Is<IReadOnlyDictionary<string, string>?>(c => c != null && c["apiKey"] == Secret), Arg.Any<CancellationToken>())
            .Returns([new ModelInfo("gpt-x", "GPT X", false)]);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/models/api-key/preview", new
        {
            credentials = new Dictionary<string, string> { ["baseUrl"] = "https://ghost.example", ["apiKey"] = Secret },
            gatewayId = (Guid?)null,
        });

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        var model = Assert.Single(body.EnumerateArray());
        Assert.Equal("gpt-x", model.GetProperty("id").GetString());
        Assert.Equal("GPT X", model.GetProperty("name").GetString());
        Assert.False(model.GetProperty("supportsUltraMode").GetBoolean());
        await factory.Repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await factory.Repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task Preview_GatewayId_UsesStoredCredentialsWithOverrides()
    {
        using var factory = new GatewayApiFactory();
        var provider = AddProvider(factory, "api-key", ApiKeyFields);
        var configuration = Store(factory, "api-key", ApiKeyCredentials());
        provider.ListModelsAsync(
                Arg.Is<IReadOnlyDictionary<string, string>?>(c => c != null && c["apiKey"] == Secret && c["baseUrl"] == "https://override.example"),
                Arg.Any<CancellationToken>())
            .Returns([new ModelInfo("gpt-y", "gpt-y", false)]);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/models/api-key/preview", new
        {
            credentials = new Dictionary<string, string> { ["baseUrl"] = "https://override.example", ["apiKey"] = "" },
            gatewayId = configuration.Id,
        });

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal("gpt-y", Assert.Single(body.EnumerateArray()).GetProperty("id").GetString());
    }

    [Fact]
    public async Task Preview_UnknownGateway_Returns404()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "api-key", ApiKeyFields);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/models/api-key/preview", new { gatewayId = Guid.NewGuid() });

        await ReadProblemDetailAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Preview_GatewayOfAnotherType_Returns400()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "api-key", ApiKeyFields);
        AddProvider(factory, "anthropic-subscription", SubscriptionFields);
        var configuration = Store(factory, "anthropic-subscription", new Dictionary<string, string> { ["oauthAccessToken"] = Secret });
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/models/api-key/preview", new { gatewayId = configuration.Id });

        var detail = await ReadProblemDetailAsync(response, HttpStatusCode.BadRequest);
        Assert.Contains("'anthropic-subscription'", detail);
    }

    [Fact]
    public async Task Preview_UnknownProviderType_Returns400()
    {
        using var factory = new GatewayApiFactory();
        AddProvider(factory, "api-key", ApiKeyFields);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/models/typo/preview", new { });

        await ReadProblemDetailAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Preview_MissingRequiredKeys_Returns400WithoutCallingTheProvider()
    {
        using var factory = new GatewayApiFactory();
        var provider = AddProvider(factory, "api-key", ApiKeyFields);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/models/api-key/preview", new
        {
            credentials = new Dictionary<string, string> { ["apiKey"] = Secret },
        });

        Assert.Equal("Fill in baseUrl to list models.", await ReadProblemDetailAsync(response, HttpStatusCode.BadRequest));
        await provider.DidNotReceiveWithAnyArgs().ListModelsAsync(default, default);
    }

    [Fact]
    public async Task Preview_Subscription_ReturnsTheBuiltInListWithoutTheToken()
    {
        using var factory = new GatewayApiFactory();
        var provider = AddProvider(factory, "anthropic-subscription", SubscriptionFields);
        provider.ListModelsAsync(null, Arg.Any<CancellationToken>()).Returns([new ModelInfo("claude-opus-5-5", "Claude Opus 5.5", true)]);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/models/anthropic-subscription/preview", new
        {
            credentials = new Dictionary<string, string> { ["oauthAccessToken"] = Secret },
        });

        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Equal("claude-opus-5-5", Assert.Single(body.EnumerateArray()).GetProperty("id").GetString());
        await provider.DidNotReceive().ListModelsAsync(Arg.Is<IReadOnlyDictionary<string, string>?>(c => c != null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Preview_UpstreamFailure_Returns502WithoutTheSecret()
    {
        using var factory = new GatewayApiFactory();
        var provider = AddProvider(factory, "api-key", ApiKeyFields);
        provider.ListModelsAsync(Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("API key gateway returned 401 (Unauthorized)", HttpStatusCode.Unauthorized));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync("/api/models/api-key/preview", new
        {
            credentials = new Dictionary<string, string> { ["baseUrl"] = "https://gw.example", ["apiKey"] = Secret },
        });

        Assert.Equal("API key gateway returned 401 (Unauthorized)", await ReadProblemDetailAsync(response, HttpStatusCode.BadGateway));
    }

    private sealed class TestProviderException(string message, HttpStatusCode? statusCode = null)
        : GatewayProviderException(message, statusCode);
}
