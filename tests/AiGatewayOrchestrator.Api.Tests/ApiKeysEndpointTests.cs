using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayOrchestrator.Application.DTOs;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class ApiKeysEndpointTests
{
    private const string KeysRoute = "/api/api-keys";
    private const string ProtectedRoute = "/api/gateway-configurations";

    private static async Task<JsonElement> CreateKeyAsync(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync(KeysRoute, new CreateApiKeyRequest { Name = name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Create_Returns201WithTheKeyOnceAndListNeverShowsIt()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var response = await client.PostAsJsonAsync(KeysRoute, new CreateApiKeyRequest { Name = "Laptop" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var key = created.GetProperty("key").GetString()!;
        var id = created.GetProperty("id").GetGuid();
        Assert.StartsWith("aigw_", key, StringComparison.Ordinal);
        Assert.Equal($"/api/api-keys/{id}", response.Headers.Location?.OriginalString);

        var listRaw = await client.GetStringAsync(KeysRoute);
        using var list = JsonDocument.Parse(listRaw);
        Assert.Equal(["Laptop", "Claude Code"], list.RootElement.EnumerateArray().Select(item => item.GetProperty("name").GetString()));
        Assert.All(list.RootElement.EnumerateArray(), item =>
        {
            Assert.False(item.TryGetProperty("key", out _));
            Assert.False(item.TryGetProperty("hash", out _));
            Assert.Equal(["id", "name", "prefix", "createdAt", "lastUsedAt", "revokedAt"], item.EnumerateObject().Select(property => property.Name));
        });
        Assert.DoesNotContain(key, listRaw, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.ApiKeys.Keys.Single(stored => stored.Id == id).Hash, listRaw, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "API key name must not be blank.")]
    [InlineData("   ", "API key name must not be blank.")]
    [InlineData(null, "API key name must not be blank.")]
    public async Task Create_BlankName_Returns400(string? name, string message)
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var response = await client.PostAsJsonAsync(KeysRoute, new CreateApiKeyRequest { Name = name });

        Assert.Equal(message, await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Create_TooLongName_Returns400()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var response = await client.PostAsJsonAsync(KeysRoute, new CreateApiKeyRequest { Name = new string('n', 101) });

        Assert.Equal("API key name must be at most 100 characters.", await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task CreatedKey_WorksOnApiAndRevokeStopsIt()
    {
        using var factory = new GatewayApiFactory(apiKey: null);
        factory.UseConfigurations();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;
        var created = await CreateKeyAsync(client, "Laptop");
        using var keyClient = factory.CreateClientWithKey(created.GetProperty("key").GetString()!);

        using var before = await keyClient.GetAsync(ProtectedRoute);
        using var revoke = await client.DeleteAsync($"{KeysRoute}/{created.GetProperty("id").GetGuid()}");
        using var after = await keyClient.GetAsync(ProtectedRoute);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        await AuthTestHelpers.AssertProblemAsync(after, HttpStatusCode.Unauthorized);
        var listed = (await client.GetFromJsonAsync<JsonElement>(KeysRoute)).EnumerateArray().Single(item => item.GetProperty("name").GetString() == "Laptop");
        Assert.NotEqual(JsonValueKind.Null, listed.GetProperty("revokedAt").ValueKind);
    }

    [Fact]
    public async Task Revoke_IsIdempotent()
    {
        using var factory = new GatewayApiFactory();
        var (client, apiKey) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var first = await client.DeleteAsync($"{KeysRoute}/{apiKey.Id}");
        var revokedAt = factory.ApiKeys.Keys.Single().RevokedAt;
        using var second = await client.DeleteAsync($"{KeysRoute}/{apiKey.Id}");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.Equal(revokedAt, factory.ApiKeys.Keys.Single().RevokedAt);
    }

    [Fact]
    public async Task Revoke_UnknownId_Returns404()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var response = await client.DeleteAsync($"{KeysRoute}/{Guid.NewGuid()}");

        await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ApiKeys_CannotManageKeys_Returns403()
    {
        using var factory = new GatewayApiFactory();
        var (client, apiKey) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;
        using var keyClient = factory.CreateClientWithKey(apiKey.Key);
        using var legacyClient = factory.CreateAuthenticatedClient();

        using var list = await keyClient.GetAsync(KeysRoute);
        using var create = await keyClient.PostAsJsonAsync(KeysRoute, new CreateApiKeyRequest { Name = "minted" });
        using var revoke = await keyClient.DeleteAsync($"{KeysRoute}/{apiKey.Id}");
        using var legacyCreate = await legacyClient.PostAsJsonAsync(KeysRoute, new CreateApiKeyRequest { Name = "minted" });

        await AuthTestHelpers.AssertProblemAsync(list, HttpStatusCode.Forbidden);
        await AuthTestHelpers.AssertProblemAsync(create, HttpStatusCode.Forbidden);
        await AuthTestHelpers.AssertProblemAsync(revoke, HttpStatusCode.Forbidden);
        await AuthTestHelpers.AssertProblemAsync(legacyCreate, HttpStatusCode.Forbidden);
        Assert.Single(factory.ApiKeys.Keys);
        Assert.True(factory.ApiKeys.Keys.Single().IsActive);
    }

    [Fact]
    public async Task ApiKeys_WithoutAnyCredentials_Returns401()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(KeysRoute);

        await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ManagedKey_WithASessionCookieToo_IsJudgedAsAnApiKey()
    {
        using var factory = new GatewayApiFactory();
        var (client, apiKey) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;
        client.DefaultRequestHeaders.Add(GatewayApiFactory.ApiKeyHeader, apiKey.Key);

        using var response = await client.GetAsync(KeysRoute);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task LegacyKey_StillWorksAlongsideManagedKeys()
    {
        using var factory = new GatewayApiFactory();
        factory.UseConfigurations();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;
        using var legacyClient = factory.CreateAuthenticatedClient();

        using var response = await legacyClient.GetAsync(ProtectedRoute);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ManagedKey_LastUsedAtIsWrittenAtMostOncePerMinute()
    {
        using var factory = new GatewayApiFactory(apiKey: null);
        factory.UseConfigurations();
        var (client, apiKey) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;
        using var keyClient = factory.CreateClientWithKey(apiKey.Key);

        for (var request = 0; request < 3; request++)
        {
            using var response = await keyClient.GetAsync(ProtectedRoute);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(1, factory.ApiKeys.RecordedUses);
        var listed = (await client.GetFromJsonAsync<JsonElement>(KeysRoute)).EnumerateArray().Single();
        Assert.NotEqual(JsonValueKind.Null, listed.GetProperty("lastUsedAt").ValueKind);
    }

    [Fact]
    public async Task ManagedKey_WrongOrUnknown_Returns401WithoutEchoingIt()
    {
        using var factory = new GatewayApiFactory(apiKey: null);
        const string unknown = "aigw_unknown-key-that-must-not-be-echoed";
        using var keyClient = factory.CreateClientWithKey(unknown);

        using var response = await keyClient.GetAsync(ProtectedRoute);

        await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.DoesNotContain(unknown, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains(unknown, StringComparison.Ordinal));
    }
}
