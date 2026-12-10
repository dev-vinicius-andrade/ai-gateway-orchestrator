using System.Data;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// EF Core admin store. The first admin is inserted inside a serializable transaction that first
/// checks the table is empty: of two simultaneous setups PostgreSQL aborts one (serialization
/// failure, or a unique violation for the same username), which is reported as "an admin exists".
/// </summary>
internal sealed class PostgresAdminUserRepository(GatewayDbContext context) : IAdminUserRepository
{
    public Task<bool> AnyAsync(CancellationToken cancellationToken = default) =>
        context.AdminUsers.AnyAsync(cancellationToken);

    public async Task<AdminUser?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await context.AdminUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

        return entity is null ? null : AdminUserMapping.ToDomain(entity);
    }

    public async Task<AdminUser?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        var normalized = AdminUsername.Normalize(username);
        var entity = await context.AdminUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.NormalizedUsername == normalized, cancellationToken);

        return entity is null ? null : AdminUserMapping.ToDomain(entity);
    }

    public async Task<bool> TryAddFirstAsync(AdminUser admin, CancellationToken cancellationToken = default)
    {
        try
        {
            return await AddWhenNoneExistsAsync(admin, cancellationToken);
        }
        catch (Exception exception) when (IsConcurrentInsertConflict(exception))
        {
            context.ChangeTracker.Clear();
            return false;
        }
    }

    public Task UpdateAsync(AdminUser admin, CancellationToken cancellationToken = default) =>
        context.AdminUsers
            .Where(e => e.Id == admin.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(e => e.PasswordHash, admin.PasswordHash)
                    .SetProperty(e => e.PasswordChangedAt, admin.PasswordChangedAt),
                cancellationToken);

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default) =>
        context.AdminUsers.ExecuteDeleteAsync(cancellationToken);

    private async Task<bool> AddWhenNoneExistsAsync(AdminUser admin, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        if (await context.AdminUsers.AnyAsync(cancellationToken))
            return false;

        context.AdminUsers.Add(AdminUserMapping.ToEntity(admin));
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static bool IsConcurrentInsertConflict(Exception exception) =>
        ExceptionChain(exception).OfType<PostgresException>().Any(postgres =>
            postgres.SqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation);

    private static IEnumerable<Exception> ExceptionChain(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            yield return current;
    }
}
