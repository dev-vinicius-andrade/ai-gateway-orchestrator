using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services;

public sealed partial class SetupApplicationService(
    IAdminUserRepository admins,
    IApiKeyApplicationService apiKeys,
    ISetupCodeService setupCode,
    IAdminPasswordHasher passwordHasher,
    TimeProvider timeProvider,
    ILogger<SetupApplicationService> logger) : ISetupApplicationService
{
    /// <summary>Name of the API key created by setup.</summary>
    public const string FirstApiKeyName = "Claude Code";

    public async Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken = default)
    {
        var setupRequired = !await admins.AnyAsync(cancellationToken);
        if (setupRequired)
            setupCode.EnsureIssued();

        return setupRequired;
    }

    public async Task<SetupResult> CompleteSetupAsync(SetupRequest request, CancellationToken cancellationToken = default)
    {
        await EnsureSetupRequiredAsync(cancellationToken);
        var username = AdminUsername.From(request.Username);
        var password = AdminPassword.From(request.Password);
        EnsureSetupCodeAccepted(request.SetupCode);

        var admin = AdminUser.Create(username, passwordHasher.Hash(password.Value), timeProvider.GetUtcNow());
        await AddFirstAdminAsync(admin, cancellationToken);
        setupCode.Complete();
        LogSetupCompleted(logger, admin.Username.Value);

        var apiKey = await apiKeys.CreateAsync(new CreateApiKeyRequest { Name = FirstApiKeyName }, cancellationToken);
        return new SetupResult(AdminSession.From(admin), apiKey);
    }

    public async Task IssueSetupCodeIfRequiredAsync(CancellationToken cancellationToken = default)
    {
        if (await admins.AnyAsync(cancellationToken))
            return;

        setupCode.Issue();
    }

    public async Task ResetAdminsAsync(CancellationToken cancellationToken = default)
    {
        var deleted = await admins.DeleteAllAsync(cancellationToken);
        LogAdminsReset(logger, deleted);
    }

    private async Task EnsureSetupRequiredAsync(CancellationToken cancellationToken)
    {
        if (await admins.AnyAsync(cancellationToken))
            throw new SetupAlreadyCompleteException();
    }

    private void EnsureSetupCodeAccepted(string? candidate)
    {
        switch (setupCode.Verify(candidate))
        {
            case SetupCodeVerdict.Accepted:
                return;
            case SetupCodeVerdict.SetupCompleted:
                throw new SetupAlreadyCompleteException();
            case SetupCodeVerdict.RejectedAndReplaced:
                throw InvalidSetupCodeException.Replaced();
            default:
                throw InvalidSetupCodeException.NotValid();
        }
    }

    // The repository guarantees at most one first admin even for simultaneous requests.
    private async Task AddFirstAdminAsync(AdminUser admin, CancellationToken cancellationToken)
    {
        if (!await admins.TryAddFirstAsync(admin, cancellationToken))
            throw new SetupAlreadyCompleteException();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "First-run setup completed: admin {Username} created")]
    private static partial void LogSetupCompleted(ILogger logger, string username);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auth:ResetAdmin is true: deleted {Count} admin account(s). API keys and gateways are kept. Complete setup again with the new setup code, then remove Auth__ResetAdmin from the environment.")]
    private static partial void LogAdminsReset(ILogger logger, int count);
}
