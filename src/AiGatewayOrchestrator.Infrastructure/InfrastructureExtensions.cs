using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Infrastructure.Configuration;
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

        services.AddOptions<ApiKeyGatewayOptions>()
            .Bind(configuration.GetSection(ApiKeyGatewayOptions.SectionName));
        services.AddOptions<SummarizationOptions>()
            .Bind(configuration.GetSection(SummarizationOptions.SectionName));

        // Typed HttpClients via IHttpClientFactory: credentials stay per-request on the
        // HttpRequestMessage, never baked into the shared handler configuration.
        // Forwarding registrations are transient so typed clients never outlive an
        // IHttpClientFactory handler lifetime (no captive dependency).
        services.AddHttpClient<AnthropicSubscriptionProvider>();
        services.AddHttpClient<ApiKeyGatewayProvider>();
        services.AddHttpClient<OpenAiTextSummarizationClient>();

        services.AddTransient<IGatewayProvider>(sp => sp.GetRequiredService<AnthropicSubscriptionProvider>());
        services.AddTransient<IGatewayProvider>(sp => sp.GetRequiredService<ApiKeyGatewayProvider>());
        services.AddTransient<ITextSummarizationClient>(sp => sp.GetRequiredService<OpenAiTextSummarizationClient>());

        return services;
    }
}