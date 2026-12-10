using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Tests.Services.Auth;

/// <summary>Atomic in-memory admin store, so concurrency tests exercise the real "first admin wins" contract.</summary>
internal sealed class InMemoryAdminUserRepository : IAdminUserRepository
{
    private readonly Lock _gate = new();
    private readonly List<AdminUser> _admins = [];

    public IReadOnlyList<AdminUser> Admins
    {
        get
        {
            using var scope = _gate.EnterScope();
            return [.. _admins];
        }
    }

    public async Task<bool> AnyAsync(CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        using var scope = _gate.EnterScope();
        return _admins.Count > 0;
    }

    public Task<AdminUser?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        return Task.FromResult(_admins.FirstOrDefault(admin => admin.Id == id));
    }

    public Task<AdminUser?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        var normalized = AdminUsername.Normalize(username);
        return Task.FromResult(_admins.FirstOrDefault(admin => admin.Username.Normalized == normalized));
    }

    public async Task<bool> TryAddFirstAsync(AdminUser admin, CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        using var scope = _gate.EnterScope();
        if (_admins.Count > 0)
            return false;

        _admins.Add(admin);
        return true;
    }

    public Task UpdateAsync(AdminUser admin, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        var count = _admins.Count;
        _admins.Clear();
        return Task.FromResult(count);
    }
}
