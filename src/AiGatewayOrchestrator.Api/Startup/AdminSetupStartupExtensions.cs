using AiGatewayOrchestrator.Api.Authentication;
using AiGatewayOrchestrator.Application.Interfaces;

namespace AiGatewayOrchestrator.Api.Startup;

internal static class AdminSetupStartupExtensions
{
    /// <summary>
    /// Runs after migrations: applies <c>Auth:ResetAdmin</c> (deletes every admin; a failure stops
    /// startup), then issues and logs the first-run setup code when no admin exists. If the admin
    /// check fails the API still starts: the code is issued on the first setup status request.
    /// </summary>
    public static async Task PrepareAdminSetupAsync(this WebApplication app, CancellationToken cancellationToken = default)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var setup = scope.ServiceProvider.GetRequiredService<ISetupApplicationService>();

        await ResetAdminsWhenRequestedAsync(app, setup, cancellationToken);
        await IssueSetupCodeAsync(app, setup, cancellationToken);
    }

    private static async Task ResetAdminsWhenRequestedAsync(WebApplication app, ISetupApplicationService setup, CancellationToken cancellationToken)
    {
        if (!AuthOptions.Read(app.Configuration).ResetAdmin)
            return;

        await setup.ResetAdminsAsync(cancellationToken);
    }

    private static async Task IssueSetupCodeAsync(WebApplication app, ISetupApplicationService setup, CancellationToken cancellationToken)
    {
        try
        {
            await setup.IssueSetupCodeIfRequiredAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            app.Logger.LogError(exception, "Could not check whether first-run setup is needed; the setup code will be issued when the web UI asks for the setup status.");
        }
    }
}
