using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AiGatewayOrchestrator.Infrastructure;

public static class InfrastructureExtensions
{
    private const string DataProtectionApplicationName = "AiGatewayOrchestrator";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<GatewayDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("GatewayDb")));

        services.AddCredentialProtection(configuration);
        services.AddScoped<IGatewayConfigurationRepository, PostgresGatewayConfigurationRepository>();
        services.AddScoped<IRoutingHistoryStore, PostgresRoutingHistoryStore>();
        services.AddOptions<RoutingHistoryOptions>()
            .Bind(configuration.GetSection(RoutingHistoryOptions.SectionName))
            .Validate(options => options.MaxEntries >= 1, $"{RoutingHistoryOptions.SectionName}:MaxEntries must be at least 1.")
            .ValidateOnStart();

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName));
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

    /// <summary>
    /// Applies every pending EF Core migration to the gateway database. Throws when the
    /// database is unreachable or a migration fails, so the caller can abort startup.
    /// </summary>
    public static async Task ApplyGatewayDatabaseMigrationsAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<GatewayDbContext>();

        await context.Database.MigrateAsync(cancellationToken);
    }

    private static void AddCredentialProtection(this IServiceCollection services, IConfiguration configuration)
    {
        var keyStorage = configuration.GetSection(DataProtectionKeyStorageOptions.SectionName)
            .Get<DataProtectionKeyStorageOptions>() ?? new DataProtectionKeyStorageOptions();

        var dataProtection = services.AddDataProtection()
            .SetApplicationName(DataProtectionApplicationName);
        PersistKeysWhenConfigured(dataProtection, keyStorage.KeysPath);

        services.AddSingleton<GatewayCredentialsProtector>();
        services.AddSingleton<GatewayConfigurationMapping>();
    }

    private static void PersistKeysWhenConfigured(IDataProtectionBuilder dataProtection, string? keysPath)
    {
        if (string.IsNullOrWhiteSpace(keysPath))
            return;

        dataProtection.PersistKeysToFileSystem(Directory.CreateDirectory(keysPath));
    }
}
