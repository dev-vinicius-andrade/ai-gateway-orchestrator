using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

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

    // Existing gateways must stay enabled when the column is added.
    [Fact]
    public void AddGatewayEnabled_AddsANotNullColumnDefaultingToTrue()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=model_check")
            .Options;
        using var context = new GatewayDbContext(options);
        var migrator = context.GetService<IMigrator>();

        var script = migrator.GenerateScript(fromMigration: "20261209040042_AddRoutingHistory", toMigration: "20261209150000_AddGatewayEnabled");

        Assert.Contains("""ALTER TABLE "GatewayConfigurations" ADD "Enabled" boolean NOT NULL DEFAULT TRUE;""", script);
    }

    [Fact]
    public void AddAdminAndApiKeys_CreatesBothTablesWithUniqueIndexes()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=model_check")
            .Options;
        using var context = new GatewayDbContext(options);
        var migrator = context.GetService<IMigrator>();

        var script = migrator.GenerateScript(fromMigration: "20261209150000_AddGatewayEnabled", toMigration: "20261209200000_AddAdminAndApiKeys");

        Assert.Contains("""CREATE TABLE "AdminUsers" """, script);
        Assert.Contains("""CREATE TABLE "ApiKeys" """, script);
        Assert.Contains("""CREATE UNIQUE INDEX "IX_AdminUsers_NormalizedUsername" ON "AdminUsers" ("NormalizedUsername");""", script);
        Assert.Contains("""CREATE UNIQUE INDEX "IX_ApiKeys_Hash" ON "ApiKeys" ("Hash");""", script);
        Assert.DoesNotContain("GatewayConfigurations", script);
    }
}
