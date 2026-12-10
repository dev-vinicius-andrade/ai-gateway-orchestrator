using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IApiKeyApplicationService
{
    /// <summary>Every key, revoked ones included, newest first; never a key or a hash.</summary>
    Task<IReadOnlyList<ApiKeyResponse>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a key and returns it in full, the only time it is ever available.</summary>
    /// <exception cref="Domain.Exceptions.InvalidApiKeyNameException">The name is blank or too long.</exception>
    Task<CreatedApiKeyResponse> CreateAsync(CreateApiKeyRequest request, CancellationToken cancellationToken = default);

    /// <summary>Revokes a key; revoking a revoked key changes nothing.</summary>
    /// <exception cref="Domain.Exceptions.ApiKeyNotFoundException">No key has this id.</exception>
    Task RevokeAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The active managed key matching <paramref name="presentedKey"/>, or null. Records the use at most once a minute.</summary>
    Task<ApiKeyIdentity?> AuthenticateAsync(string presentedKey, CancellationToken cancellationToken = default);
}
