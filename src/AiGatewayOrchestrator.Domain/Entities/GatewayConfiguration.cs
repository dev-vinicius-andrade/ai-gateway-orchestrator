using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Domain.Entities;

public sealed class GatewayConfiguration
{
    // Match the database column lengths (GatewayDbContext uses these constants).
    public const int MaxNameLength = 256;
    public const int MaxProviderTypeLength = 128;
    public const int MaxModelIdLength = 256;

    public Guid Id { get; }
    public string Name { get; private set; }
    public string ProviderType { get; private set; }
    public Priority Priority { get; private set; }
    public string ModelId { get; private set; }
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
        bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var now = DateTimeOffset.UtcNow;

        return new GatewayConfiguration(
            Guid.CreateVersion7(),
            RequireText(name, "name", MaxNameLength),
            RequireText(providerType, "providerType", MaxProviderTypeLength),
            priority,
            RequireText(modelId, "modelId", MaxModelIdLength),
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
        bool enabled = true) =>
        new(id, name, providerType, priority, modelId, effortLevel, ultraMode, enabled, credentials, createdAt, updatedAt);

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

    public void UpdateModel(string modelId)
    {
        ModelId = RequireText(modelId, "modelId", MaxModelIdLength);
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

    private static string RequireText(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw InvalidGatewayConfigurationException.Blank(field);

        return value.Length <= maxLength ? value : throw InvalidGatewayConfigurationException.TooLong(field, maxLength);
    }
}