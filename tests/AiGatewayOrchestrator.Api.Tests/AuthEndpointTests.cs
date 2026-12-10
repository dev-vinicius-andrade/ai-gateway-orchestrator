using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayOrchestrator.Application.DTOs;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class AuthEndpointTests
{
    private const string LoginRoute = "/api/auth/login";
    private const string MeRoute = "/api/auth/me";
    private const string NewPassword = "a brand new password";

    private static LoginRequest Login(string? username = GatewayApiFactory.AdminUsername, string? password = GatewayApiFactory.AdminPassword) =>
        new() { Username = username, Password = password };

    private static async Task<HttpClient> SignInAsync(GatewayApiFactory factory, string password = GatewayApiFactory.AdminPassword)
    {
        var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(LoginRoute, Login(password: password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    [Fact]
    public async Task Login_BeforeSetup_Returns409()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(LoginRoute, Login());

        Assert.Equal("Complete setup first.", await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Login_Success_ReturnsUsernameAndSetsAStrictHttpOnlyPersistentCookie()
    {
        using var factory = new GatewayApiFactory();
        var (setupClient, _) = await factory.CreateAdminSessionAsync();
        setupClient.Dispose();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        using var response = await client.PostAsJsonAsync(LoginRoute, Login(username: " ADMIN "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(GatewayApiFactory.AdminUsername, body.GetProperty("username").GetString());
        var cookie = AuthTestHelpers.SessionSetCookie(response).ToLowerInvariant();
        Assert.Contains("httponly", cookie, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", cookie, StringComparison.Ordinal);
        Assert.Contains("path=/", cookie, StringComparison.Ordinal);
        Assert.Contains("expires=", cookie, StringComparison.Ordinal);
        Assert.DoesNotContain("secure", cookie, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_OverHttps_MarksTheCookieSecure()
    {
        using var factory = new GatewayApiFactory();
        var (setupClient, _) = await factory.CreateAdminSessionAsync();
        setupClient.Dispose();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, BaseAddress = new Uri("https://localhost") });

        using var response = await client.PostAsJsonAsync(LoginRoute, Login());

        Assert.Contains("secure", AuthTestHelpers.SessionSetCookie(response).ToLowerInvariant(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_WrongPasswordAndUnknownUser_GiveTheSame401()
    {
        using var factory = new GatewayApiFactory();
        var (setupClient, _) = await factory.CreateAdminSessionAsync();
        setupClient.Dispose();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        using var wrongPassword = await client.PostAsJsonAsync(LoginRoute, Login(password: "not the password"));
        using var unknownUser = await client.PostAsJsonAsync(LoginRoute, Login(username: "nobody"));

        var wrongPasswordDetail = await AuthTestHelpers.AssertProblemAsync(wrongPassword, HttpStatusCode.Unauthorized);
        var unknownUserDetail = await AuthTestHelpers.AssertProblemAsync(unknownUser, HttpStatusCode.Unauthorized);
        Assert.Equal("Wrong username or password.", wrongPasswordDetail);
        Assert.Equal(wrongPasswordDetail, unknownUserDetail);
        Assert.False(wrongPassword.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Login_EleventhAttemptInAMinute_Returns429()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var allowed = await client.PostAsJsonAsync(LoginRoute, Login());
            Assert.Equal(HttpStatusCode.Conflict, allowed.StatusCode);
        }

        using var limited = await client.PostAsJsonAsync(LoginRoute, Login());

        Assert.Equal("Too many attempts. Wait a minute and try again.", await AuthTestHelpers.AssertProblemAsync(limited, HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task Setup_EleventhAttemptInAMinute_Returns429()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();
        var request = new SetupRequest { SetupCode = "x", Username = "admin", Password = "short" };

        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var allowed = await client.PostAsJsonAsync("/api/setup", request);
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        using var limited = await client.PostAsJsonAsync("/api/setup", request);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Me_WithSession_ReturnsTheUsername()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        var me = await client.GetFromJsonAsync<JsonElement>(MeRoute);

        Assert.Equal(GatewayApiFactory.AdminUsername, me.GetProperty("username").GetString());
    }

    [Fact]
    public async Task Me_WithoutSession_Returns401ProblemDetails()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(MeRoute);

        Assert.False(string.IsNullOrWhiteSpace(await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.Unauthorized)));
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Me_WithApiKey_Returns403()
    {
        using var factory = new GatewayApiFactory();
        var (client, apiKey) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;
        using var keyClient = factory.CreateClientWithKey(apiKey.Key);
        using var legacyClient = factory.CreateAuthenticatedClient();

        using var withManagedKey = await keyClient.GetAsync(MeRoute);
        using var withLegacyKey = await legacyClient.GetAsync(MeRoute);

        await AuthTestHelpers.AssertProblemAsync(withManagedKey, HttpStatusCode.Forbidden);
        await AuthTestHelpers.AssertProblemAsync(withLegacyKey, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Logout_ClearsTheSession()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var logout = await client.PostAsync("/api/auth/logout", content: null);
        using var me = await client.GetAsync(MeRoute);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Session_EndsWhenTheAdminIsDeleted()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        await factory.Admins.DeleteAllAsync();
        using var me = await client.GetAsync(MeRoute);

        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_KeepsThisSessionEndsOthersAndChangesTheLogin()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;
        using var otherSession = await SignInAsync(factory);

        using var change = await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest { CurrentPassword = GatewayApiFactory.AdminPassword, NewPassword = NewPassword });

        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        using var thisSession = await client.GetAsync(MeRoute);
        using var endedSession = await otherSession.GetAsync(MeRoute);
        Assert.Equal(HttpStatusCode.OK, thisSession.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, endedSession.StatusCode);

        using var anonymous = factory.CreateClient();
        using var oldPassword = await anonymous.PostAsJsonAsync(LoginRoute, Login());
        using var newPassword = await anonymous.PostAsJsonAsync(LoginRoute, Login(password: NewPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WrongCurrentPassword_Returns400()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var response = await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest { CurrentPassword = "not the password", NewPassword = NewPassword });

        Assert.Equal("The current password is wrong.", await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task ChangePassword_TooShortNewPassword_Returns400()
    {
        using var factory = new GatewayApiFactory();
        var (client, _) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;

        using var response = await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest { CurrentPassword = GatewayApiFactory.AdminPassword, NewPassword = "short" });

        Assert.Equal("Password must be at least 12 characters.", await AuthTestHelpers.AssertProblemAsync(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task ChangePassword_WithApiKey_Returns403()
    {
        using var factory = new GatewayApiFactory();
        var (client, apiKey) = await factory.CreateAdminSessionAsync();
        using var ownedClient = client;
        using var keyClient = factory.CreateClientWithKey(apiKey.Key);

        using var response = await keyClient.PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest { CurrentPassword = GatewayApiFactory.AdminPassword, NewPassword = NewPassword });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
