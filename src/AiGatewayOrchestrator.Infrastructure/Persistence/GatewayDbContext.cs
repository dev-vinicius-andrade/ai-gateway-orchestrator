using AiGatewayOrchestrator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

public sealed class GatewayDbContext(DbContextOptions<GatewayDbContext> options) : DbContext(options)
{
    internal DbSet<GatewayConfigurationEntity> GatewayConfigurations => Set<GatewayConfigurationEntity>();

    internal DbSet<RoutingHistoryEntryEntity> RoutingHistoryEntries => Set<RoutingHistoryEntryEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigureGatewayConfigurations(modelBuilder);
        ConfigureRoutingHistoryEntries(modelBuilder);
    }

    private static void ConfigureRoutingHistoryEntries(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<RoutingHistoryEntryEntity>();

        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedNever();
        entity.Property(e => e.Outcome).HasMaxLength(16).IsRequired();
        entity.Property(e => e.ServedByGatewayName).HasMaxLength(256);
        entity.Property(e => e.AttemptsJson).IsRequired();

        entity.HasIndex(e => e.OccurredAt);
    }

    private static void ConfigureGatewayConfigurations(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<GatewayConfigurationEntity>();

        entity.HasKey(e => e.Id);
        entity.Property(e => e.Name).HasMaxLength(GatewayConfiguration.MaxNameLength).IsRequired();
        entity.Property(e => e.ProviderType).HasMaxLength(GatewayConfiguration.MaxProviderTypeLength).IsRequired();
        entity.Property(e => e.ModelId).HasMaxLength(GatewayConfiguration.MaxModelIdLength).IsRequired();
        entity.Property(e => e.EffortLevel).HasMaxLength(32).IsRequired();
        entity.Property(e => e.CredentialsJson).IsRequired();
        // Existing rows become enabled. The sentinel is true so EF sends an explicit false on
        // insert (with the CLR default false as sentinel, a false would be replaced by the default).
        entity.Property(e => e.Enabled).HasDefaultValue(true).HasSentinel(true);

        entity.HasIndex(e => e.Priority);
    }
}