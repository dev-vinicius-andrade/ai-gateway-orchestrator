using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

public sealed class MigrationConsistencyTests
{
    // Builds the production (Npgsql) model without opening a connection and compares it
    // with the migrations' model snapshot: a model change without a migration fails here.
    [Fact]
    public void NpgsqlModel_HasNoChangesMissingFromMigrations()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=model_check")
            .Options;
        using var context = new GatewayDbContext(options);

        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public void Migrations_IncludeRoutingHistory()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=model_check")
            .Options;
        using var context = new GatewayDbContext(options);

        Assert.Contains(context.Database.GetMigrations(), id => id.EndsWith("_AddRoutingHistory", StringComparison.Ordinal));
    }
}
