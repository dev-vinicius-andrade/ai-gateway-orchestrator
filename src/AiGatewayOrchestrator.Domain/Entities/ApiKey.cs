using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Domain.Entities;

/// <summary>
/// A managed API key for <c>/v1</c> and <c>/api</c> clients. Only the SHA-256 <see cref="Hash"/> of
/// the full key and a short display <see cref="Prefix"/> are kept; the key itself is shown once.
/// </summary>
public sealed class ApiKey
{
    public const int MaxNameLength = 100;
    public const int PrefixLength = 8;

    /// <summary><see cref="LastUsedAt"/> is written at most once per interval per key.</summary>
    public static readonly TimeSpan UseRecordingInterval = TimeSpan.FromMinutes(1);

    public Guid Id { get; }
    public string Name { get; }
    public string Prefix { get; }
    public string Hash { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? LastUsedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive => RevokedAt is null;

    private ApiKey(
        Guid id,
        string name,
        string prefix,
        string hash,
        DateTimeOffset createdAt,
        DateTimeOffset? lastUsedAt,
        DateTimeOffset? revokedAt)
    {
        Id = id;
        Name = name;
        Prefix = prefix;
        Hash = hash;
        CreatedAt = createdAt;
        LastUsedAt = lastUsedAt;
        RevokedAt = revokedAt;
    }

    public static ApiKey Create(string? name, string prefix, string hash, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);

        return new ApiKey(Guid.CreateVersion7(now), RequireName(name), prefix, hash, now, null, null);
    }

    public static ApiKey Rehydrate(
        Guid id,
        string name,
        string prefix,
        string hash,
        DateTimeOffset createdAt,
        DateTimeOffset? lastUsedAt,
        DateTimeOffset? revokedAt) =>
        new(id, name, prefix, hash, createdAt, lastUsedAt, revokedAt);

    /// <summary>Revokes the key; revoking a revoked key keeps the original revocation time.</summary>
    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;

    /// <summary>True when the use at <paramref name="now"/> should be written (never used, or last written an interval ago).</summary>
    public bool ShouldRecordUse(DateTimeOffset now) =>
        LastUsedAt is not { } lastUsedAt || now - lastUsedAt >= UseRecordingInterval;

    public void RecordUse(DateTimeOffset now) => LastUsedAt = now;

    private static string RequireName(string? name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0)
            throw InvalidApiKeyNameException.Blank();

        return trimmed.Length <= MaxNameLength ? trimmed : throw InvalidApiKeyNameException.TooLong(MaxNameLength);
    }
}
