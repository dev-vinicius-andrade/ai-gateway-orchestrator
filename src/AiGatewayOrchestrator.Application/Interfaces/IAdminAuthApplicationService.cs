using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IAdminAuthApplicationService
{
    /// <exception cref="Domain.Exceptions.SetupRequiredException">No admin exists yet.</exception>
    /// <exception cref="Domain.Exceptions.WrongUsernameOrPasswordException">Unknown username or wrong password (same message).</exception>
    Task<AdminSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>Changes the admin's password and returns the session for the new password (other sessions end).</summary>
    /// <exception cref="Domain.Exceptions.WrongCurrentPasswordException">The current password does not match.</exception>
    /// <exception cref="Domain.Exceptions.InvalidAdminAccountException">The new password breaks the rules.</exception>
    Task<AdminSession> ChangePasswordAsync(Guid adminId, ChangePasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>True while the admin exists and <paramref name="sessionStamp"/> belongs to the current password.</summary>
    Task<bool> IsSessionCurrentAsync(Guid adminId, long sessionStamp, CancellationToken cancellationToken = default);
}
