using AiGatewayOrchestrator.Infrastructure;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Api.Startup;

internal static class DatabaseMigrationExtensions
{
    /// <summary>
    /// Applies pending EF Core migrations before the API serves requests, unless
    /// <c>Database:MigrateOnStartup</c> is false. A failure is logged and rethrown so the
    /// process stops instead of serving against an outdated or unreachable database.
    /// </summary>
    public static async Task ApplyDatabaseMigrationsIfEnabledAsync(
        this WebApplication app,
        CancellationToken cancellationToken = default)
    {
        var databaseOptions = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        if (!databaseOptions.MigrateOnStartup)
        {
            app.Logger.LogInformation("Skipping database migrations: {ConfigurationKey} is false.", "Database:MigrateOnStartup");
            return;
        }

        app.Logger.LogInformation("Applying pending database migrations.");
        try
        {
            await app.Services.ApplyGatewayDatabaseMigrationsAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            app.Logger.LogCritical(exception, "Applying database migrations failed; the API will not start.");
            throw;
        }

        app.Logger.LogInformation("Database migrations are up to date.");
    }
}
