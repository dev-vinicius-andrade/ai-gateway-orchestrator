using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Interfaces;

public interface IAdminUserRepository
{
    /// <summary>True once first-run setup has created an admin.</summary>
    Task<bool> AnyAsync(CancellationToken cancellationToken = default);

    Task<AdminUser?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Finds the admin whose username equals <paramref name="username"/> ignoring case and surrounding spaces.</summary>
    Task<AdminUser?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores <paramref name="admin"/> only when no admin exists yet, atomically: of two concurrent
    /// calls at most one returns true. False means an admin already exists.
    /// </summary>
    Task<bool> TryAddFirstAsync(AdminUser admin, CancellationToken cancellationToken = default);

    Task UpdateAsync(AdminUser admin, CancellationToken cancellationToken = default);

    /// <summary>Deletes every admin (recovery); returns how many were deleted.</summary>
    Task<int> DeleteAllAsync(CancellationToken cancellationToken = default);
}
