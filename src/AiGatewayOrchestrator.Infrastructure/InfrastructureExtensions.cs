using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Infrastructure.Compatibility;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using AiGatewayOrchestrator.Infrastructure.Providers;
using AiGatewayOrchestrator.Infrastructure.Security;
using AiGatewayOrchestrator.Infrastructure.Sessions;
using AiGatewayOrchestrator.Infrastructure.Usage;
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
        services.AddScoped<IAdminUserRepository, PostgresAdminUserRepository>();
        services.AddScoped<IApiKeyRepository, PostgresApiKeyRepository>();
        services.AddScoped<IGatewayHealthRepository, PostgresGatewayHealthRepository>();
        services.AddScoped<IRelayEventStore, PostgresRelayEventStore>();
        services.AddScoped<IGatewayUsageStore, PostgresGatewayUsageStore>();
        services.AddHostedService<GatewayUsageWriterService>();
        services.AddHostedService<RelayEventWriterService>();
        services.AddHostedService<RelayEventRetentionService>();
        services.AddSingleton<IAdminPasswordHasher, AdminPasswordHasher>();
        services.AddSingleton<IApiKeySecrets, ApiKeySecrets>();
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
        services.AddOptions<AnthropicGatewayOptions>()
            .Bind(configuration.GetSection(AnthropicGatewayOptions.SectionName))
            .Validate(options => options.HasValidBaseUrl(), $"{AnthropicGatewayOptions.SectionName}:BaseUrl must be an absolute http(s) URL.")
            .ValidateOnStart();
        services.AddOptions<GatewayCompatibilityOptions>()
            .Bind(configuration.GetSection(GatewayCompatibilityOptions.SectionName))
            .Validate(options => options.CheckTimeout > TimeSpan.Zero, $"{GatewayCompatibilityOptions.SectionName}:CheckTimeout must be positive.")
            .Validate(options => options.ClaudeCodeCliTimeout > TimeSpan.Zero, $"{GatewayCompatibilityOptions.SectionName}:ClaudeCodeCliTimeout must be positive.")
            .ValidateOnStart();

        // Typed HttpClients via IHttpClientFactory: credentials stay per-request on the
        // HttpRequestMessage, never baked into the shared handler configuration.
        // Forwarding registrations are transient so typed clients never outlive an
        // IHttpClientFactory handler lifetime (no captive dependency).
        services.AddHttpClient<AnthropicSubscriptionProvider>();
        services.AddHttpClient<AnthropicApiKeyProvider>();
        services.AddHttpClient<ApiKeyGatewayProvider>();
        services.AddHttpClient<OpenAiTextSummarizationClient>();
        // A streamed reply may run for many minutes: the relay enforces first-event and idle
        // timeouts itself, so the client's own 100 s default must not cut streams off.
        services.AddHttpClient<AnthropicMessagesUpstream>(client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddSingleton<UpstreamSessionClients>();
        // Compatibility checks enforce their own per-check deadline through a CancellationTokenSource.
        services.AddHttpClient<HttpGatewayCompatibilityProbe>(client => client.Timeout = Timeout.InfiniteTimeSpan);

        services.AddTransient<IGatewayProvider>(sp => sp.GetRequiredService<AnthropicSubscriptionProvider>());
        services.AddTransient<IGatewayProvider>(sp => sp.GetRequiredService<AnthropicApiKeyProvider>());
        services.AddTransient<IGatewayProvider>(sp => sp.GetRequiredService<ApiKeyGatewayProvider>());
        services.AddTransient<ITextSummarizationClient>(sp => sp.GetRequiredService<OpenAiTextSummarizationClient>());
        services.AddTransient<IAnthropicMessagesUpstream>(sp => sp.GetRequiredService<AnthropicMessagesUpstream>());
        services.AddSingleton<IClaudeCodeCliRunner, ProcessClaudeCodeCliRunner>();
        services.AddTransient<IGatewayCompatibilityProbe, ClaudeCodeCliCompatibilityProbe>();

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
