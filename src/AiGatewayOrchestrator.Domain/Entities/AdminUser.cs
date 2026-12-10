using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Domain.Entities;

/// <summary>
/// The operator account that signs in to the manager UI. Holds only a password hash. A session
/// stays valid while its <see cref="SessionStamp"/> matches: changing the password ends every
/// other session.
/// </summary>
public sealed class AdminUser
{
    public Guid Id { get; }
    public AdminUsername Username { get; }
    public string PasswordHash { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset PasswordChangedAt { get; private set; }

    /// <summary>
    /// Identifies the current password in a session cookie. Millisecond precision, so the value
    /// survives a database round trip (PostgreSQL stores microseconds, .NET ticks are finer).
    /// </summary>
    public long SessionStamp => PasswordChangedAt.ToUnixTimeMilliseconds();

    private AdminUser(Guid id, AdminUsername username, string passwordHash, DateTimeOffset createdAt, DateTimeOffset passwordChangedAt)
    {
        Id = id;
        Username = username;
        PasswordHash = passwordHash;
        CreatedAt = createdAt;
        PasswordChangedAt = passwordChangedAt;
    }

    public static AdminUser Create(AdminUsername username, string passwordHash, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        return new AdminUser(Guid.CreateVersion7(now), username, passwordHash, now, now);
    }

    public static AdminUser Rehydrate(
        Guid id,
        AdminUsername username,
        string passwordHash,
        DateTimeOffset createdAt,
        DateTimeOffset passwordChangedAt) =>
        new(id, username, passwordHash, createdAt, passwordChangedAt);

    /// <summary>Replaces the password hash; every session issued before <paramref name="now"/> stops being valid.</summary>
    public void ChangePasswordHash(string passwordHash, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        PasswordChangedAt = now;
    }

    public bool IsSessionCurrent(long sessionStamp) => sessionStamp == SessionStamp;
}
