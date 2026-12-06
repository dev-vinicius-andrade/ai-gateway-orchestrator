using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal sealed class GatewayDbContextFactory : IDesignTimeDbContextFactory<GatewayDbContext>
{
    public GatewayDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<GatewayDbContext>();
        optionsBuilder.UseNpgsql("Host=localhost;Database=gateway_design_time;Username=design_time");

        return new GatewayDbContext(optionsBuilder.Options);
    }
}