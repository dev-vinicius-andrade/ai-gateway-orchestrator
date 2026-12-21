using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Domain.Entities;

public sealed class GatewayConfiguration
{
    // Match the database column lengths (GatewayDbContext uses these constants).
    public const int MaxNameLength = 256;
    public const int MaxProviderTypeLength = 128;
    public const int MaxModelIdLength = 256;

    /// <summary>The most fallback models one gateway may list.</summary>
    public const int MaxFallbackModels = 10;

    private const string FallbackModelIdsField = "fallbackModelIds";

    public Guid Id { get; }
    public string Name { get; private set; }
    public string ProviderType { get; private set; }
    public Priority Priority { get; private set; }
    /// <summary>The primary model: always tried first.</summary>
    public string ModelId { get; private set; }

    /// <summary>
    /// Models tried in this order, on the same gateway, after <see cref="ModelId"/> failed with a
    /// model-specific error; may be empty. Trimmed, unique (ignoring case) and never the primary model.
    /// </summary>
    public IReadOnlyList<string> FallbackModelIds { get; private set; }

    /// <summary>Every model of the gateway in the order they are tried: the primary first, then the fallbacks.</summary>
    public IReadOnlyList<string> Models => [ModelId, .. FallbackModelIds];
    public EffortLevel EffortLevel { get; private set; }
    public bool UltraMode { get; private set; }

    /// <summary>The per-gateway switch: a disabled gateway is kept but never routed to.</summary>
    public bool Enabled { get; private set; }
    public IReadOnlyDictionary<string, string> Credentials { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private GatewayConfiguration(
        Guid id,
        string name,
        string providerType,
        Priority priority,
        string modelId,
        IReadOnlyList<string> fallbackModelIds,
        EffortLevel effortLevel,
        bool ultraMode,
        bool enabled,
        IReadOnlyDictionary<string, string> credentials,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        Name = name;
        ProviderType = providerType;
        Priority = priority;
        ModelId = modelId;
        FallbackModelIds = fallbackModelIds;
        EffortLevel = effortLevel;
        UltraMode = ultraMode;
        Enabled = enabled;
        Credentials = credentials;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public static GatewayConfiguration Create(
        string name,
        string providerType,
        Priority priority,
        string modelId,
        EffortLevel effortLevel,
        bool ultraMode,
        IReadOnlyDictionary<string, string> credentials,
        bool enabled = true,
        IEnumerable<string>? fallbackModelIds = null)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var now = DateTimeOffset.UtcNow;
        var primaryModelId = RequireText(modelId, "modelId", MaxModelIdLength);

        return new GatewayConfiguration(
            Guid.CreateVersion7(),
            RequireText(name, "name", MaxNameLength),
            RequireText(providerType, "providerType", MaxProviderTypeLength),
            priority,
            primaryModelId,
            RequireFallbackModels(fallbackModelIds ?? [], primaryModelId),
            effortLevel,
            ultraMode,
            enabled,
            credentials,
            now,
            now);
    }

    public static GatewayConfiguration Rehydrate(
        Guid id,
        string name,
        string providerType,
        Priority priority,
        string modelId,
        EffortLevel effortLevel,
        bool ultraMode,
        IReadOnlyDictionary<string, string> credentials,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        bool enabled = true,
        IEnumerable<string>? fallbackModelIds = null) =>
        new(id, name, providerType, priority, modelId, [.. fallbackModelIds ?? []], effortLevel, ultraMode, enabled, credentials, createdAt, updatedAt);

    public void UpdatePriority(Priority priority)
    {
        Priority = priority;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Rename(string name)
    {
        Name = RequireText(name, "name", MaxNameLength);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Changes the primary model. A model that is already one of the fallbacks is refused: change
    /// both at once with <see cref="ChangeModels"/> to promote a fallback to primary.
    /// </summary>
    public void UpdateModel(string modelId)
    {
        var primaryModelId = RequireText(modelId, "modelId", MaxModelIdLength);
        EnsureNotAFallback(primaryModelId, FallbackModelIds);
        ModelId = primaryModelId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Replaces the ordered fallback models (an empty list clears them), validated against the current primary model.</summary>
    public void UpdateFallbackModels(IEnumerable<string> fallbackModelIds)
    {
        ArgumentNullException.ThrowIfNull(fallbackModelIds);
        FallbackModelIds = RequireFallbackModels(fallbackModelIds, ModelId);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Changes the primary model and the fallbacks together, validating the fallbacks against the new primary.</summary>
    public void ChangeModels(string modelId, IEnumerable<string> fallbackModelIds)
    {
        ArgumentNullException.ThrowIfNull(fallbackModelIds);
        var primaryModelId = RequireText(modelId, "modelId", MaxModelIdLength);
        FallbackModelIds = RequireFallbackModels(fallbackModelIds, primaryModelId);
        ModelId = primaryModelId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UpdateEffort(EffortLevel effort)
    {
        EffortLevel = effort;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void ToggleUltraMode(bool enabled)
    {
        UltraMode = enabled;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Turns the gateway on: routing, the Messages relay and the status probe use it again.</summary>
    public void Enable()
    {
        Enabled = true;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Turns the gateway off without deleting it: routing, the Messages relay and the status probe skip it.</summary>
    public void Disable()
    {
        Enabled = false;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UpdateCredentials(IReadOnlyDictionary<string, string> credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        Credentials = credentials;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Changes credentials key by key: <paramref name="keysToRemove"/> are deleted first, then
    /// every entry of <paramref name="valuesToSet"/> with a non-blank value sets or replaces its
    /// key (blank values keep the stored one). Keys mentioned in neither stay as they are.
    /// Nothing to remove or set leaves the configuration untouched.
    /// </summary>
    public void ReviseCredentials(IEnumerable<string> keysToRemove, IReadOnlyDictionary<string, string> valuesToSet)
    {
        ArgumentNullException.ThrowIfNull(keysToRemove);
        ArgumentNullException.ThrowIfNull(valuesToSet);

        var removals = keysToRemove.ToList();
        if (removals.Count == 0 && !valuesToSet.Values.Any(HasText))
            return;

        Credentials = MergeCredentials(Credentials, removals, valuesToSet);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// The credential merge rule of <see cref="ReviseCredentials"/> as a pure function: a new map
    /// without <paramref name="keysToRemove"/>, then with every non-blank entry of
    /// <paramref name="valuesToSet"/> set. <paramref name="current"/> is never changed.
    /// </summary>
    public static IReadOnlyDictionary<string, string> MergeCredentials(
        IReadOnlyDictionary<string, string> current,
        IEnumerable<string> keysToRemove,
        IReadOnlyDictionary<string, string> valuesToSet)
    {
        var replacements = valuesToSet.Where(entry => HasText(entry.Value)).ToList();
        var dropped = keysToRemove.Concat(replacements.Select(entry => entry.Key)).ToHashSet(StringComparer.Ordinal);

        return current
            .Where(entry => !dropped.Contains(entry.Key))
            .Concat(replacements)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
    }

    private static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);

    private static IReadOnlyList<string> RequireFallbackModels(IEnumerable<string> fallbackModelIds, string primaryModelId)
    {
        var fallbacks = fallbackModelIds.Select(RequireFallbackModel).ToList();
        EnsureAtMostMaxFallbacks(fallbacks);
        EnsureNoDuplicate(fallbacks);
        EnsureNotAFallback(primaryModelId, fallbacks);
        return fallbacks.AsReadOnly();
    }

    private static string RequireFallbackModel(string? modelId) =>
        RequireText(modelId?.Trim(), FallbackModelIdsField, MaxModelIdLength);

    private static void EnsureAtMostMaxFallbacks(IReadOnlyList<string> fallbacks)
    {
        if (fallbacks.Count > MaxFallbackModels)
            throw InvalidGatewayConfigurationException.TooManyFallbackModels(MaxFallbackModels);
    }

    private static void EnsureNoDuplicate(IReadOnlyList<string> fallbacks)
    {
        var duplicate = fallbacks
            .GroupBy(modelId => modelId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw InvalidGatewayConfigurationException.DuplicateFallbackModel(duplicate.Key);
    }

    private static void EnsureNotAFallback(string primaryModelId, IReadOnlyList<string> fallbacks)
    {
        var primary = primaryModelId.Trim();
        if (fallbacks.Any(fallback => string.Equals(fallback, primary, StringComparison.OrdinalIgnoreCase)))
            throw InvalidGatewayConfigurationException.FallbackRepeatsPrimaryModel(primary);
    }

    private static string RequireText(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw InvalidGatewayConfigurationException.Blank(field);

        return value.Length <= maxLength ? value : throw InvalidGatewayConfigurationException.TooLong(field, maxLength);
    }
}