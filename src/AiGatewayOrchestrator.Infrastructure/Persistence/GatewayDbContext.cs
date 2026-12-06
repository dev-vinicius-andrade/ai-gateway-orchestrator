using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

public sealed class GatewayDbContext(DbContextOptions<GatewayDbContext> options) : DbContext(options)
{
    internal DbSet<GatewayConfigurationEntity> GatewayConfigurations => Set<GatewayConfigurationEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<GatewayConfigurationEntity>();

        entity.HasKey(e => e.Id);
        entity.Property(e => e.Name).HasMaxLength(256).IsRequired();
        entity.Property(e => e.ProviderType).HasMaxLength(128).IsRequired();
        entity.Property(e => e.ModelId).HasMaxLength(256).IsRequired();
        entity.Property(e => e.EffortLevel).HasMaxLength(32).IsRequired();
        entity.Property(e => e.CredentialsJson).IsRequired();

        entity.HasIndex(e => e.Priority);
    }
}