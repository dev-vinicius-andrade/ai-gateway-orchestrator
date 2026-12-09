using System.Net;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class StartupMigrationTests
{
    private const string UnreachableDatabase = "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=3";

    [Fact]
    public void MigrateOnStartup_WithUnreachableDatabase_FailsStartupLoudly()
    {
        using var factory = new GatewayApiFactory(settings: new Dictionary<string, string>
        {
            ["Database:MigrateOnStartup"] = "true",
            ["ConnectionStrings:GatewayDb"] = UnreachableDatabase,
        });

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(factory.Logs.Entries, entry => entry.Level == LogLevel.Critical && entry.Exception is not null);
    }

    [Fact]
    public async Task MigrateOnStartupDisabled_StartsWithoutDatabase()
    {
        using var factory = new GatewayApiFactory(settings: new Dictionary<string, string>
        {
            ["ConnectionStrings:GatewayDb"] = UnreachableDatabase,
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Level == LogLevel.Critical);
    }
}
