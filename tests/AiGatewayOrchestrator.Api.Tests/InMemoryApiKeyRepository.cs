using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>Thread-safe in-memory API key store; <see cref="RecordedUses"/> counts LastUsedAt writes.</summary>
public sealed class InMemoryApiKeyRepository : IApiKeyRepository
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, ApiKey> _keys = [];
    private int _recordedUses;

    public IReadOnlyList<ApiKey> Keys
    {
        get
        {
            using var scope = _gate.EnterScope();
            return [.. _keys.Values.Select(Copy)];
        }
    }

    public int RecordedUses
    {
        get
        {
            using var scope = _gate.EnterScope();
            return _recordedUses;
        }
    }

    public Task<IReadOnlyList<ApiKey>> GetAllNewestFirstAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        IReadOnlyList<ApiKey> keys = _keys.Values.OrderByDescending(key => key.CreatedAt).ThenByDescending(key => key.Id).Select(Copy).ToList();
        return Task.FromResult(keys);
    }

    public Task<ApiKey?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        return Task.FromResult(_keys.TryGetValue(id, out var key) ? Copy(key) : null);
    }

    public Task<ApiKey?> GetByHashAsync(string hash, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        var key = _keys.Values.FirstOrDefault(candidate => candidate.Hash == hash);
        return Task.FromResult(key is null ? null : Copy(key));
    }

    public Task AddAsync(ApiKey apiKey, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        _keys.Add(apiKey.Id, Copy(apiKey));
        return Task.CompletedTask;
    }

    public Task UpdateAsync(ApiKey apiKey, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        if (!_keys.ContainsKey(apiKey.Id))
            throw new ApiKeyNotFoundException(apiKey.Id);

        _keys[apiKey.Id] = Copy(apiKey);
        return Task.CompletedTask;
    }

    public Task RecordUseAsync(Guid id, DateTimeOffset usedAt, CancellationToken cancellationToken = default)
    {
        using var scope = _gate.EnterScope();
        if (!_keys.TryGetValue(id, out var key))
            return Task.CompletedTask;

        _keys[id] = ApiKey.Rehydrate(key.Id, key.Name, key.Prefix, key.Hash, key.CreatedAt, usedAt, key.RevokedAt);
        _recordedUses++;
        return Task.CompletedTask;
    }

    private static ApiKey Copy(ApiKey key) =>
        ApiKey.Rehydrate(key.Id, key.Name, key.Prefix, key.Hash, key.CreatedAt, key.LastUsedAt, key.RevokedAt);
}
