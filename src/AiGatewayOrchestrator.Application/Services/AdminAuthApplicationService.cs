using System.Diagnostics.CodeAnalysis;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services;

public sealed partial class AdminAuthApplicationService(
    IAdminUserRepository admins,
    IAdminPasswordHasher passwordHasher,
    TimeProvider timeProvider,
    ILogger<AdminAuthApplicationService> logger) : IAdminAuthApplicationService
{
    public async Task<AdminSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        await EnsureSetupCompleteAsync(cancellationToken);
        var admin = await admins.GetByUsernameAsync(request.Username ?? "", cancellationToken);
        EnsurePasswordMatches(admin, request.Password ?? "");

        return AdminSession.From(admin);
    }

    public async Task<AdminSession> ChangePasswordAsync(Guid adminId, ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var admin = await admins.GetByIdAsync(adminId, cancellationToken) ?? throw new WrongUsernameOrPasswordException();
        EnsureCurrentPassword(admin, request.CurrentPassword ?? "");
        var newPassword = AdminPassword.From(request.NewPassword);

        admin.ChangePasswordHash(passwordHasher.Hash(newPassword.Value), timeProvider.GetUtcNow());
        await admins.UpdateAsync(admin, cancellationToken);
        LogPasswordChanged(logger, admin.Username.Value);

        return AdminSession.From(admin);
    }

    public async Task<bool> IsSessionCurrentAsync(Guid adminId, long sessionStamp, CancellationToken cancellationToken = default)
    {
        var admin = await admins.GetByIdAsync(adminId, cancellationToken);
        return admin?.IsSessionCurrent(sessionStamp) ?? false;
    }

    private async Task EnsureSetupCompleteAsync(CancellationToken cancellationToken)
    {
        if (!await admins.AnyAsync(cancellationToken))
            throw new SetupRequiredException();
    }

    // An unknown username still costs one hash verification, so timing does not reveal which usernames exist.
    private void EnsurePasswordMatches([NotNull] AdminUser? admin, string password)
    {
        if (admin is null)
        {
            passwordHasher.VerifyAgainstDecoy(password);
            throw RejectSignIn();
        }

        if (!passwordHasher.Verify(admin.PasswordHash, password))
            throw RejectSignIn();
    }

    private void EnsureCurrentPassword(AdminUser admin, string currentPassword)
    {
        if (!passwordHasher.Verify(admin.PasswordHash, currentPassword))
            throw new WrongCurrentPasswordException();
    }

    private WrongUsernameOrPasswordException RejectSignIn()
    {
        LogSignInRejected(logger);
        return new WrongUsernameOrPasswordException();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected an admin sign-in: wrong username or password")]
    private static partial void LogSignInRejected(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin {Username} changed the password; other sessions are signed out")]
    private static partial void LogPasswordChanged(ILogger logger, string username);
}
