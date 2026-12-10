using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class AdminResetStartupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private static async Task SeedAdminAndKeyAsync(GatewayApiFactory factory)
    {
        await factory.Admins.TryAddFirstAsync(AdminUser.Create(AdminUsername.From("old-admin"), "hash", Now));
        await factory.ApiKeys.AddAsync(ApiKey.Create("Claude Code", "abcdefgh", new string('a', 64), Now));
    }

    [Fact]
    public async Task ResetAdmin_DeletesAdminsKeepsKeysWarnsAndIssuesANewCode()
    {
        using var factory = new GatewayApiFactory(settings: new Dictionary<string, string> { ["Auth:ResetAdmin"] = "true" });
        await SeedAdminAndKeyAsync(factory);
        using var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<JsonElement>("/api/setup/status");

        Assert.True(status.GetProperty("setupRequired").GetBoolean());
        Assert.Empty(factory.Admins.Admins);
        Assert.Single(factory.ApiKeys.Keys);
        Assert.Contains(factory.Logs.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("Auth:ResetAdmin", StringComparison.Ordinal));
        Assert.NotEmpty(factory.ReadLatestSetupCode());
    }

    [Fact]
    public async Task WithoutResetAdmin_ExistingAdminIsKeptAndNoCodeIsLogged()
    {
        using var factory = new GatewayApiFactory();
        await SeedAdminAndKeyAsync(factory);
        using var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<JsonElement>("/api/setup/status");

        Assert.False(status.GetProperty("setupRequired").GetBoolean());
        Assert.Single(factory.Admins.Admins);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.StartsWith("First-run setup code:", StringComparison.Ordinal));
    }

    [Fact]
    public void SessionDays_BelowOne_FailsStartup()
    {
        using var factory = new GatewayApiFactory(settings: new Dictionary<string, string> { ["Auth:SessionDays"] = "0" });

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }
}
