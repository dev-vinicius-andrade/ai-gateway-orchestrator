using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>Thread-safe in-memory admin store with the same "first admin wins" guarantee as the database one.</summary>
public sealed class InMemoryAdminUserRepository : IAdminUserRepository
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, AdminUser> _admins = [];

    public IReadOnlyList<AdminUser> Admins
    {
        get
        {
            using var scope = _gate.EnterScope();
            return [.. _admins.Values];
        }
    }

    public Task<bool> AnyAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        return Task.FromResult(_admins.Count > 0);
    }

    public Task<AdminUser?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        return Task.FromResult(_admins.TryGetValue(id, out var admin) ? Copy(admin) : null);
    }

    public Task<AdminUser?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        var normalized = AdminUsername.Normalize(username);
        var admin = _admins.Values.FirstOrDefault(candidate => candidate.Username.Normalized == normalized);
        return Task.FromResult(admin is null ? null : Copy(admin));
    }

    public Task<bool> TryAddFirstAsync(AdminUser admin, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        if (_admins.Count > 0)
            return Task.FromResult(false);

        _admins[admin.Id] = Copy(admin);
        return Task.FromResult(true);
    }

    public Task UpdateAsync(AdminUser admin, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        _admins[admin.Id] = Copy(admin);
        return Task.CompletedTask;
    }

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        var count = _admins.Count;
        _admins.Clear();
        return Task.FromResult(count);
    }

    // Stored and returned instances are separate, like rows loaded from a database.
    private static AdminUser Copy(AdminUser admin) =>
        AdminUser.Rehydrate(admin.Id, admin.Username, admin.PasswordHash, admin.CreatedAt, admin.PasswordChangedAt);
}
