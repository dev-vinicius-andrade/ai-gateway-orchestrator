using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Interfaces;

public interface IApiKeyRepository
{
    /// <summary>Every key, revoked ones included, newest first.</summary>
    Task<IReadOnlyList<ApiKey>> GetAllNewestFirstAsync(CancellationToken cancellationToken = default);

    Task<ApiKey?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The key whose SHA-256 hash (lower-case hex) is <paramref name="hash"/>, revoked or not.</summary>
    Task<ApiKey?> GetByHashAsync(string hash, CancellationToken cancellationToken = default);

    Task AddAsync(ApiKey apiKey, CancellationToken cancellationToken = default);

    /// <summary>Persists a revocation.</summary>
    Task UpdateAsync(ApiKey apiKey, CancellationToken cancellationToken = default);

    /// <summary>Writes <paramref name="usedAt"/> as the key's last use without loading it.</summary>
    Task RecordUseAsync(Guid id, DateTimeOffset usedAt, CancellationToken cancellationToken = default);
}
