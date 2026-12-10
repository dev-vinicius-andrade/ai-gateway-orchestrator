using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayOrchestrator.Application.DTOs;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class SetupEndpointTests
{
    private const string SetupRoute = "/api/setup";
    private const string StatusRoute = "/api/setup/status";

    private static SetupRequest Request(string code, string? username = GatewayApiFactory.AdminUsername, string? password = GatewayApiFactory.AdminPassword) =>
        new() { SetupCode = code, Username = username, Password = password };

    private static IReadOnlyList<CapturedLogEntry> SetupCodeLogs(GatewayApiFactory factory) =>
        factory.Logs.Entries.Where(entry => entry.Message.StartsWith("First-run setup code:", StringComparison.Ordinal)).ToList();

    [Fact]
    public async Task Startup_WithoutAdmin_LogsTheSetupCodeOnceAtWarning()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/healthz");

        var entry = Assert.Single(SetupCodeLogs(factory));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Matches("^First-run setup code: [A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}\\. Open the web UI and enter it on the setup page\\.$", entry.Message);
    }

    [Theory]
    [InlineData(GatewayApiFactory.TestApiKey, true)]
    [InlineData(null, false)]
    public async Task Status_BeforeSetup_IsAnonymousAndReportsTheLegacyKey(string? legacyKey, bool legacyConfigured)
    {
        using var factory = new GatewayApiFactory(legacyKey);
        using var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<JsonElement>(StatusRoute);

        Assert.True(status.GetProperty("setupRequired").GetBoolean());
        Assert.Equal(legacyConfigured, status.GetProperty("legacyApiKeyConfigured").GetBoolean());
    }

    [Fact]
    public async Task Setup_Success_CreatesAdminSignsInAndReturnsAWorkingKey()
    {
        using var factory = new GatewayApiFactory(apiKey: null);
        factory.UseConfigurations();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        using var response = await client.PostAsJsonAsync(SetupRoute, Request(factory.ReadLatestSetupCode(), username: "  Admin  "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Admin", body.GetProperty("username").GetString());
        var apiKey = body.GetProperty("apiKey");
        var key = apiKey.GetProperty("key").GetString()!;
        Assert.StartsWith("aigw_", key, StringComparison.Ordinal);
        Assert.Equal("Claude Code", apiKey.GetProperty("name").GetString());
        Assert.Equal(key.Substring(5, 8), apiKey.GetProperty("prefix").GetString());
        Assert.Equal(JsonValueKind.Null, apiKey.GetProperty("lastUsedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, apiKey.GetProperty("revokedAt").ValueKind);
        Assert.True(apiKey.TryGetProperty("id", out _));
        Assert.True(apiKey.TryGetProperty("createdAt", out _));

        var admin = Assert.Single(factory.Admins.Admins);
        Assert.Equal("Admin", admin.Username.Value);
        Assert.DoesNotContain(GatewayApiFactory.AdminPassword, admin.PasswordHash, StringComparison.Ordinal);
        Assert.NotEmpty(AuthTestHelpers.SessionSetCookie(response));

        using var keyClient = factory.CreateClientWithKey(key);
        using var apiResponse = await keyClient.GetAsync("/api/gateway-configurations");
        using var v1Response = await keyClient.PostAsync("/v1/messages", JsonContent.Create(new { model = "m", max_tokens = 1, messages = new[] { new { role = "user", content = "hi" } } }));
        Assert.Equal(HttpStatusCode.OK, apiResponse.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, v1Response.StatusCode);
    }

    [Fact]
    public async Task Setup_SessionCookieWorksForTheManagerApi()
    {
        using var factory = new GatewayApiFactory(apiKey: null);
        factory.UseConfigurations();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var response = await client.GetAsync("/api/gateway-configurations");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Setup_ClearsTheCodeAndStatusReportsDone()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        var status = await client.GetFromJsonAsync<JsonElement>(StatusRoute);

        Assert.False(status.GetProperty("setupRequired").GetBoolean());
        Assert.Single(SetupCodeLogs(factory));
    }

    [Fact]
    public async Task Setup_WhenAlreadyDone_Returns409()
    {
        using var factory = new GatewayApiFactory();
        var code = factory.ReadLatestSetupCode();
        var (first, _) = await factory.CreateAdminSessionAsync();
        using var ownedFirst = first;
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(SetupRoute, Request(code, username: "second"));

        Assert.Equal("Setup is already complete.", await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.Conflict));
        Assert.Single(factory.Admins.Admins);
    }

    [Theory]
    [InlineData("", GatewayApiFactory.AdminPassword, "Username must be between 1 and 64 characters.")]
    [InlineData(null, GatewayApiFactory.AdminPassword, "Username must be between 1 and 64 characters.")]
    [InlineData("admin", "elevenchars", "Password must be at least 12 characters.")]
    [InlineData("admin", null, "Password must be at least 12 characters.")]
    public async Task Setup_InvalidAccount_Returns400(string? username, string? password, string message)
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(SetupRoute, Request(factory.ReadLatestSetupCode(), username, password));

        Assert.Equal(message, await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.BadRequest));
        Assert.Empty(factory.Admins.Admins);
    }

    [Fact]
    public async Task Setup_TooLongUsernameOrPassword_Returns400()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();
        var code = factory.ReadLatestSetupCode();

        using var longUsername = await client.PostAsJsonAsync(SetupRoute, Request(code, username: new string('u', 65)));
        using var longPassword = await client.PostAsJsonAsync(SetupRoute, Request(code, password: new string('p', 257)));

        Assert.Equal(HttpStatusCode.BadRequest, longUsername.StatusCode);
        Assert.Equal("Password must be at most 256 characters.", await AuthTestHelpers.AssertProblemAsync(longPassword, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Setup_WrongCode_Returns400AndTheFifthMissReplacesTheCode()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();
        var original = factory.ReadLatestSetupCode();

        var details = new List<string>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.PostAsJsonAsync(SetupRoute, Request("WRNG-CODE-2345"));
            details.Add(await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.BadRequest));
        }

        Assert.All(details.Take(4), detail => Assert.Equal("The setup code is not valid.", detail));
        Assert.Equal("The setup code is not valid. A new code was written to the API log.", details[4]);
        Assert.Equal(2, SetupCodeLogs(factory).Count);
        var replacement = factory.ReadLatestSetupCode();
        Assert.NotEqual(original, replacement);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains("WRNG-CODE-2345", StringComparison.Ordinal));

        using var withOldCode = await client.PostAsJsonAsync(SetupRoute, Request(original));
        using var withNewCode = await client.PostAsJsonAsync(SetupRoute, Request(replacement.ToLowerInvariant().Replace("-", " ")));
        Assert.Equal(HttpStatusCode.BadRequest, withOldCode.StatusCode);
        Assert.Equal(HttpStatusCode.OK, withNewCode.StatusCode);
    }

    [Fact]
    public async Task Setup_NeverLogsThePassword()
    {
        using var factory = new GatewayApiFactory();
        var (client, apiKey) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains(GatewayApiFactory.AdminPassword, StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains(apiKey.Key, StringComparison.Ordinal));
    }
}
