using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AiGatewayOrchestrator.Infrastructure;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<GatewayDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("GatewayDb")));

        services.AddScoped<IGatewayConfigurationRepository, PostgresGatewayConfigurationRepository>();
        services.AddSingleton<IGatewayProvider, AnthropicSubscriptionProvider>();
        services.AddSingleton<IGatewayProvider, ApiKeyGatewayProvider>();

        return services;
    }
}