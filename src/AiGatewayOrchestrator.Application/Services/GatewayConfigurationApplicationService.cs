using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class GatewayConfigurationApplicationService(
    IGatewayConfigurationRepository repository,
    IEnumerable<IGatewayProvider> providers,
    IProviderTypePolicy providerTypePolicy,
    IModelCatalogCache modelCatalogCache,
    IGatewayHealthTracker healthTracker) : IGatewayConfigurationApplicationService
{
    private static readonly IReadOnlyDictionary<string, string> NoCredentials = new Dictionary<string, string>();

    public async Task<GatewayConfigurationResponse> CreateAsync(
        CreateGatewayConfigurationRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureCanBeEnabled(request.ProviderType, currentlyEnabled: false, requestedEnabled: request.Enabled);
        var configuration = MapToEntity(request, enabledByDefault: providerTypePolicy.IsEnabled(request.ProviderType));
        EnsureProviderSupported(configuration.ProviderType);
        EnsureRequiredCredentials(configuration);
        var saved = await repository.AddAsync(configuration, cancellationToken);
        modelCatalogCache.Invalidate();
        return await ToResponseAsync(saved, cancellationToken);
    }

    public async Task<GatewayConfigurationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        return await ToResponseAsync(configuration, cancellationToken);
    }

    public async Task<IReadOnlyList<GatewayConfigurationResponse>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var configurations = await repository.GetAllOrderedByPriorityAsync(cancellationToken);
        var board = await healthTracker.GetBoardAsync(cancellationToken);
        return configurations.Select(configuration => ToResponse(configuration, board)).ToList();
    }

    public async Task<GatewayConfigurationResponse> UpdateAsync(
        Guid id,
        UpdateGatewayConfigurationRequest request,
        CancellationToken cancellationToken = default)
    {
        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        var wasEnabled = configuration.Enabled;
        EnsureCanBeEnabled(configuration.ProviderType, configuration.Enabled, request.Enabled);
        ApplyUpdates(configuration, request);
        EnsureRequiredCredentials(configuration);
        await repository.UpdateAsync(configuration, cancellationToken);
        modelCatalogCache.Invalidate();
        await ResetHealthWhenSwitchedOnAsync(configuration, wasEnabled, cancellationToken);
        return await ToResponseAsync(configuration, cancellationToken);
    }

    public async Task<GatewayConfigurationResponse> SetEnabledAsync(Guid id, bool enabled, CancellationToken cancellationToken = default)
    {
        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        var wasEnabled = configuration.Enabled;
        EnsureCanBeEnabled(configuration.ProviderType, configuration.Enabled, enabled);
        ApplyEnabled(configuration, enabled);
        await repository.UpdateAsync(configuration, cancellationToken);
        modelCatalogCache.Invalidate();
        await ResetHealthWhenSwitchedOnAsync(configuration, wasEnabled, cancellationToken);
        return await ToResponseAsync(configuration, cancellationToken);
    }

    public async Task ResetHealthAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        await healthTracker.ResetAsync(configuration.Id, cancellationToken);
    }

    // Switching a gateway on (a parked one included) gives it a clean circuit breaker.
    private async Task ResetHealthWhenSwitchedOnAsync(GatewayConfiguration configuration, bool wasEnabled, CancellationToken cancellationToken)
    {
        if (wasEnabled || !configuration.Enabled)
            return;

        await healthTracker.ResetAsync(configuration.Id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await repository.DeleteAsync(id, cancellationToken);
        modelCatalogCache.Invalidate();
    }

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

    public async Task<IReadOnlyList<ModelInfoResponse>> PreviewModelsAsync(
        string providerType,
        PreviewModelsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var provider = ResolveProviderOrThrow(providerType);
        var stored = await StoredCredentialsForPreviewAsync(request.GatewayId, providerType, cancellationToken);
        var credentials = GatewayConfiguration.MergeCredentials(stored, [], request.Credentials ?? NoCredentials);
        var models = await ListPreviewModelsAsync(provider, providerType, credentials, cancellationToken);
        return models.Select(m => (ModelInfoResponse)m).ToList();
    }

    private async Task<IReadOnlyDictionary<string, string>> StoredCredentialsForPreviewAsync(
        Guid? gatewayId,
        string providerType,
        CancellationToken cancellationToken)
    {
        if (gatewayId is not { } id)
            return NoCredentials;

        var configuration = await FetchOrThrowAsync(id, cancellationToken);
        EnsureSameProviderType(configuration, providerType);
        return configuration.Credentials;
    }

    private static void EnsureSameProviderType(GatewayConfiguration configuration, string providerType)
    {
        if (string.Equals(configuration.ProviderType, providerType, StringComparison.OrdinalIgnoreCase))
            return;

        throw InvalidGatewayConfigurationException.ProviderTypeMismatch(configuration.Id, configuration.ProviderType, providerType);
    }

    // A subscription preview always answers with the built-in catalog: no token is sent anywhere.
    private static Task<IReadOnlyList<ModelInfo>> ListPreviewModelsAsync(
        IGatewayProvider provider,
        string providerType,
        IReadOnlyDictionary<string, string> credentials,
        CancellationToken cancellationToken)
    {
        if (AnthropicProviderTypes.IsSubscription(providerType))
            return provider.ListModelsAsync(credentials: null, cancellationToken);

        EnsureListable(provider, credentials);
        return provider.ListModelsAsync(credentials, cancellationToken);
    }

    private static void EnsureListable(IGatewayProvider provider, IReadOnlyDictionary<string, string> credentials)
    {
        var missing = CredentialSchema.From(provider.CredentialFields).MissingRequiredKeys(credentials);
        if (missing.Count == 0)
            return;

        throw InvalidGatewayConfigurationException.MissingCredentialsForModelListing(missing);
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
            FallbackModelIds = [.. source.FallbackModelIds],
            ModelMappings = [.. source.ModelMappings.Select(mapping => new ModelMappingRequest { Match = mapping.Match, ModelId = mapping.ModelId })],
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

    // A gateway whose provider type the server configuration disables starts off unless the
    // request says otherwise (and turning it on is refused by EnsureCanBeEnabled).
    private static GatewayConfiguration MapToEntity(CreateGatewayConfigurationRequest request, bool enabledByDefault) =>
        GatewayConfiguration.Create(
            request.Name,
            request.ProviderType,
            Priority.From(request.Priority),
            request.ModelId,
            EffortLevel.From(request.EffortLevel),
            request.UltraMode,
            request.Credentials,
            request.Enabled ?? enabledByDefault,
            request.FallbackModelIds,
            request.ModelMappings?.Select(mapping => (ModelMapping)mapping));

    // Switching a gateway on is refused while its provider type is disabled in the server
    // configuration; switching off, and keeping an already-on gateway on, are always allowed.
    private void EnsureCanBeEnabled(string providerType, bool currentlyEnabled, bool? requestedEnabled)
    {
        if (requestedEnabled is not true || currentlyEnabled || providerTypePolicy.IsEnabled(providerType))
            return;

        throw InvalidGatewayConfigurationException.ProviderTypeDisabled(providerType);
    }

    private async Task<GatewayConfigurationResponse> ToResponseAsync(GatewayConfiguration configuration, CancellationToken cancellationToken) =>
        ToResponse(configuration, await healthTracker.GetBoardAsync(cancellationToken));

    private GatewayConfigurationResponse ToResponse(GatewayConfiguration configuration, GatewayHealthBoard board) =>
        GatewayConfigurationResponse.From(
            configuration,
            providerTypePolicy.IsEnabled(configuration.ProviderType),
            CredentialSchemaOf(configuration.ProviderType),
            GatewayHealthResponse.From(board.Of(configuration.Id), board.Now, healthTracker.MaxTrips));

    private CredentialSchema CredentialSchemaOf(string providerType) =>
        ProviderTypePolicy.CredentialSchemaOf(providers, providerType);

    // Stored types no provider handles have an empty schema, so they keep their current behaviour.
    private void EnsureRequiredCredentials(GatewayConfiguration configuration) =>
        CredentialSchemaOf(configuration.ProviderType).EnsureSatisfiedBy(configuration.ProviderType, configuration.Credentials);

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

        ApplyModels(configuration, request.ModelId, request.FallbackModelIds);

        if (request.ModelMappings is not null)
            configuration.UpdateModelMappings(request.ModelMappings.Select(mapping => (ModelMapping)mapping));

        if (request.EffortLevel is not null)
            configuration.UpdateEffort(EffortLevel.From(request.EffortLevel));

        if (request.UltraMode.HasValue)
            configuration.ToggleUltraMode(request.UltraMode.Value);

        configuration.ReviseCredentials(request.RemoveCredentialKeys ?? [], request.Credentials ?? NoCredentials);

        if (request.Enabled.HasValue)
            ApplyEnabled(configuration, request.Enabled.Value);
    }

    // Both given: validated together, so a fallback can become the primary in one request.
    private static void ApplyModels(GatewayConfiguration configuration, string? modelId, List<string>? fallbackModelIds)
    {
        switch (modelId, fallbackModelIds)
        {
            case ({ } primary, { } fallbacks):
                configuration.ChangeModels(primary, fallbacks);
                break;
            case ({ } primary, null):
                configuration.UpdateModel(primary);
                break;
            case (null, { } fallbacks):
                configuration.UpdateFallbackModels(fallbacks);
                break;
        }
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