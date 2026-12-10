using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>Manages API keys. Logs name and prefix only, never a key or its hash.</summary>
public sealed partial class ApiKeyApplicationService(
    IApiKeyRepository repository,
    IApiKeySecrets secrets,
    TimeProvider timeProvider,
    ILogger<ApiKeyApplicationService> logger) : IApiKeyApplicationService
{
    public async Task<IReadOnlyList<ApiKeyResponse>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var keys = await repository.GetAllNewestFirstAsync(cancellationToken);
        return keys.Select(key => (ApiKeyResponse)key).ToList();
    }

    public async Task<CreatedApiKeyResponse> CreateAsync(CreateApiKeyRequest request, CancellationToken cancellationToken = default)
    {
        var secret = secrets.Generate();
        var apiKey = ApiKey.Create(request.Name, secret.Prefix, secret.Hash, timeProvider.GetUtcNow());

        await repository.AddAsync(apiKey, cancellationToken);
        LogKeyCreated(logger, apiKey.Name, apiKey.Prefix);

        return CreatedApiKeyResponse.From(apiKey, secret.Key);
    }

    public async Task RevokeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var apiKey = await repository.GetByIdAsync(id, cancellationToken) ?? throw new ApiKeyNotFoundException(id);
        if (!apiKey.IsActive)
            return;

        apiKey.Revoke(timeProvider.GetUtcNow());
        await repository.UpdateAsync(apiKey, cancellationToken);
        LogKeyRevoked(logger, apiKey.Name, apiKey.Prefix);
    }

    public async Task<ApiKeyIdentity?> AuthenticateAsync(string presentedKey, CancellationToken cancellationToken = default)
    {
        if (!ApiKeyFormat.HasManagedKeyShape(presentedKey))
            return null;

        var apiKey = await repository.GetByHashAsync(secrets.ComputeHash(presentedKey), cancellationToken);
        if (apiKey is not { IsActive: true })
            return null;

        await RecordUseWhenDueAsync(apiKey, cancellationToken);
        return new ApiKeyIdentity(apiKey.Id, apiKey.Name);
    }

    private async Task RecordUseWhenDueAsync(ApiKey apiKey, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (!apiKey.ShouldRecordUse(now))
            return;

        await repository.RecordUseAsync(apiKey.Id, now, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created API key {ApiKeyName} (aigw_{ApiKeyPrefix}…)")]
    private static partial void LogKeyCreated(ILogger logger, string apiKeyName, string apiKeyPrefix);

    [LoggerMessage(Level = LogLevel.Information, Message = "Revoked API key {ApiKeyName} (aigw_{ApiKeyPrefix}…)")]
    private static partial void LogKeyRevoked(ILogger logger, string apiKeyName, string apiKeyPrefix);
}
