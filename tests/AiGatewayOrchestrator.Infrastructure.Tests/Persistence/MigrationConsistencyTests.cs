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

    [Fact]
    public void AddGatewayHealthAndRelayEvents_CreatesBothTables_HealthCascadingWithItsGateway()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=model_check")
            .Options;
        using var context = new GatewayDbContext(options);
        var migrator = context.GetService<IMigrator>();

        var script = migrator.GenerateScript(fromMigration: "20261209200000_AddAdminAndApiKeys", toMigration: "20261210090000_AddGatewayHealthAndRelayEvents");

        Assert.Contains("""CREATE TABLE "GatewayHealth" """, script);
        Assert.Contains("""CONSTRAINT "PK_GatewayHealth" PRIMARY KEY ("GatewayId")""", script);
        Assert.Contains("""REFERENCES "GatewayConfigurations" ("Id") ON DELETE CASCADE""", script);
        Assert.Contains("\"SessionGeneration\" integer NOT NULL DEFAULT 0", script);
        Assert.Contains("\"LastFailureReason\" character varying(300)", script);
        Assert.Contains("""CREATE TABLE "RelayEvents" """, script);
        Assert.Contains("\"PromptPreview\" character varying(200)", script);
        Assert.Contains("""CREATE INDEX "IX_RelayEvents_OccurredAt" ON "RelayEvents" ("OccurredAt");""", script);
        Assert.Contains("""CREATE INDEX "IX_RelayEvents_SessionKey_OccurredAt" ON "RelayEvents" ("SessionKey", "OccurredAt");""", script);
    }

    // Existing gateways must keep working without fallback models.
    [Fact]
    public void AddGatewayFallbackModels_AddsANotNullTextArrayDefaultingToEmpty()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=model_check")
            .Options;
        using var context = new GatewayDbContext(options);
        var migrator = context.GetService<IMigrator>();

        var script = migrator.GenerateScript(fromMigration: "20261210090000_AddGatewayHealthAndRelayEvents", toMigration: "20261221090000_AddGatewayFallbackModels");

        Assert.Contains("""ALTER TABLE "GatewayConfigurations" ADD "FallbackModelIds" text[] NOT NULL DEFAULT ARRAY[]::text[];""", script);
        Assert.DoesNotContain("CREATE TABLE", script);
    }

    // Existing gateways must keep working without model mappings.
    [Fact]
    public void AddGatewayModelMappings_AddsANotNullJsonbColumnDefaultingToAnEmptyArray()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=model_check")
            .Options;
        using var context = new GatewayDbContext(options);
        var migrator = context.GetService<IMigrator>();

        var script = migrator.GenerateScript(fromMigration: "20261221090000_AddGatewayFallbackModels", toMigration: "20261225090000_AddGatewayModelMappings");

        Assert.Contains("""ALTER TABLE "GatewayConfigurations" ADD "ModelMappings" jsonb NOT NULL DEFAULT '[]';""", script);
        Assert.DoesNotContain("CREATE TABLE", script);
    }

    // Old history rows keep null, and usage must survive its gateway: no foreign key.
    [Fact]
    public void AddTokenUsage_AddsNullableHistoryColumnsAndTheDailyTotalsTable()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseNpgsql("Host=localhost;Database=model_check;Username=model_check")
            .Options;
        using var context = new GatewayDbContext(options);
        var migrator = context.GetService<IMigrator>();

        var script = migrator.GenerateScript(fromMigration: "20261225090000_AddGatewayModelMappings", toMigration: "20261225100000_AddTokenUsage");

        Assert.Contains("""ALTER TABLE "RoutingHistoryEntries" ADD "InputTokens" integer;""", script);
        Assert.Contains("""ALTER TABLE "RoutingHistoryEntries" ADD "CacheReadTokens" integer;""", script);
        Assert.Contains("""ALTER TABLE "RoutingHistoryEntries" ADD "CacheWriteTokens" integer;""", script);
        Assert.Contains("""CREATE TABLE "GatewayUsageDaily" """, script);
        Assert.Contains("\"Day\" date NOT NULL", script);
        Assert.Contains("\"OutputTokens\" bigint NOT NULL", script);
        Assert.Contains("""PRIMARY KEY ("Day", "GatewayId", "ModelId")""", script);
        Assert.DoesNotContain("REFERENCES", script);
    }
}
