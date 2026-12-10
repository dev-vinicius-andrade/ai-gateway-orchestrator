using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class GatewayConfigurationApplicationService(
    IGatewayConfigurationRepository repository,
    IEnumerable<IGatewayProvider> providers,
    IProviderTypePolicy providerTypePolicy) : IGatewayConfigurationApplicationService
{
    public async Task<GatewayConfigurationResponse> CreateAsync(
        CreateGatewayConfigurationRequest request,
        CancellationToken cancellationToken = default)
    {
        var configuration = MapToEntity(request);
        EnsureProviderSupported(configuration.ProviderType);
        var saved = await repository.AddAsync(configuration, cancellationToken);
        return ToResponse(saved);
    }

    public async Task<GatewayConfigurationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        return ToResponse(configuration);
    }

    public async Task<IReadOnlyList<GatewayConfigurationResponse>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var configurations = await repository.GetAllOrderedByPriorityAsync(cancellationToken);
        return configurations.Select(ToResponse).ToList();
    }

    public async Task<GatewayConfigurationResponse> UpdateAsync(
        Guid id,
        UpdateGatewayConfigurationRequest request,
        CancellationToken cancellationToken = default)
    {
        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        ApplyUpdates(configuration, request);
        await repository.UpdateAsync(configuration, cancellationToken);
        return ToResponse(configuration);
    }

    public async Task<GatewayConfigurationResponse> SetEnabledAsync(Guid id, bool enabled, CancellationToken cancellationToken = default)
    {
        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        ApplyEnabled(configuration, enabled);
        await repository.UpdateAsync(configuration, cancellationToken);
        return ToResponse(configuration);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.DeleteAsync(id, cancellationToken);

    public async Task<IReadOnlyList<ModelInfoResponse>> ListModelsAsync(
        string providerType,
        CancellationToken cancellationToken = default)
    {
        var provider = ResolveProviderOrThrow(providerType);
        var models = await provider.ListModelsAsync(credentials: null, cancellationToken);
        return models.Select(m => (ModelInfoResponse)m).ToList();
    }

    public async Task<IReadOnlyList<ModelInfoResponse>> ListGatewayModelsAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        var provider = ResolveProviderOrThrow(configuration.ProviderType);
        var models = await provider.ListModelsAsync(configuration.Credentials, cancellationToken);
        return models.Select(m => (ModelInfoResponse)m).ToList();
    }

    public async Task<GatewayConfigurationResponse> CreateClaudeCodeCopyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var source = await FetchOrThrowAsync(id, cancellationToken);
        EnsureCopyableAsClaudeCode(source);
        var priority = await NextFreePriorityAsync(cancellationToken);
        return await CreateAsync(ClaudeCodeCopyRequest(source, priority), cancellationToken);
    }

    private static void EnsureCopyableAsClaudeCode(GatewayConfiguration source)
    {
        if (ApiKeyProviderType.Is(source.ProviderType))
            return;

        throw InvalidGatewayConfigurationException.NotCopyableAsAnthropicApiKey();
    }

    // "Last": one past the highest priority number in use.
    private async Task<int> NextFreePriorityAsync(CancellationToken cancellationToken)
    {
        var configurations = await repository.GetAllOrderedByPriorityAsync(cancellationToken);
        return configurations.Select(c => c.Priority.Value).DefaultIfEmpty(0).Max() + 1;
    }

    private static CreateGatewayConfigurationRequest ClaudeCodeCopyRequest(GatewayConfiguration source, int priority) =>
        new()
        {
            Name = ClaudeCodeCopyName(source.Name),
            ProviderType = AnthropicProviderTypes.ApiKey,
            Priority = priority,
            ModelId = source.ModelId,
            EffortLevel = source.EffortLevel.Value,
            UltraMode = source.UltraMode,
            Credentials = CopyCredentials(source.Credentials),
        };

    private static string ClaudeCodeCopyName(string sourceName)
    {
        var name = $"{sourceName} (Claude Code)";
        return name.Length <= GatewayConfiguration.MaxNameLength ? name : name[..GatewayConfiguration.MaxNameLength];
    }

    // Only the keys an anthropic-api-key gateway reads; the values never leave the server.
    private static Dictionary<string, string> CopyCredentials(IReadOnlyDictionary<string, string> credentials) =>
        credentials
            .Where(entry => entry.Key is ApiKeyProviderType.BaseUrlCredential or ApiKeyProviderType.ApiKeyCredential)
            .ToDictionary(entry => entry.Key, entry => entry.Value);

    private static GatewayConfiguration MapToEntity(CreateGatewayConfigurationRequest request) =>
        GatewayConfiguration.Create(
            request.Name,
            request.ProviderType,
            Priority.From(request.Priority),
            request.ModelId,
            EffortLevel.From(request.EffortLevel),
            request.UltraMode,
            request.Credentials,
            request.Enabled ?? true);

    private GatewayConfigurationResponse ToResponse(GatewayConfiguration configuration) =>
        GatewayConfigurationResponse.From(configuration, providerTypePolicy.IsEnabled(configuration.ProviderType));

    private async Task<GatewayConfiguration> FetchOrThrowAsync(Guid id, CancellationToken cancellationToken)
    {
        var configuration = await repository.GetByIdAsync(id, cancellationToken);
        return configuration ?? throw new GatewayNotFoundException(id);
    }

    private static void ApplyUpdates(GatewayConfiguration configuration, UpdateGatewayConfigurationRequest request)
    {
        if (request.Name is not null)
            configuration.Rename(request.Name);

        if (request.Priority.HasValue)
            configuration.UpdatePriority(Priority.From(request.Priority.Value));

        if (request.ModelId is not null)
            configuration.UpdateModel(request.ModelId);

        if (request.EffortLevel is not null)
            configuration.UpdateEffort(EffortLevel.From(request.EffortLevel));

        if (request.UltraMode.HasValue)
            configuration.ToggleUltraMode(request.UltraMode.Value);

        if (request.Credentials is not null)
            configuration.UpdateCredentials(request.Credentials);

        if (request.Enabled.HasValue)
            ApplyEnabled(configuration, request.Enabled.Value);
    }

    private static void ApplyEnabled(GatewayConfiguration configuration, bool enabled)
    {
        if (enabled)
            configuration.Enable();
        else
            configuration.Disable();
    }

    // Only new configurations are checked: stored rows with a type no provider handles stay
    // readable and are reported as "no provider" by routing and status.
    private void EnsureProviderSupported(string providerType)
    {
        if (providers.Any(p => p.CanHandle(providerType)))
            return;

        var supportedTypes = providers
            .Select(p => p.ProviderType)
            .Where(type => !string.IsNullOrWhiteSpace(type))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        throw new NoGatewayProviderFoundException(providerType, supportedTypes);
    }

    private IGatewayProvider ResolveProviderOrThrow(string providerType) =>
        providers.FirstOrDefault(p => p.CanHandle(providerType))
            ?? throw new NoGatewayProviderFoundException(providerType);
}