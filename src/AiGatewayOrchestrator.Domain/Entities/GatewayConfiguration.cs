using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Domain.Entities;

public sealed class GatewayConfiguration
{
    public Guid Id { get; }
    public string Name { get; private set; }
    public string ProviderType { get; private set; }
    public Priority Priority { get; private set; }
    public string ModelId { get; private set; }
    public EffortLevel EffortLevel { get; private set; }
    public bool UltraMode { get; private set; }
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
        IReadOnlyDictionary<string, string> credentials)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerType);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        ArgumentNullException.ThrowIfNull(credentials);

        var now = DateTimeOffset.UtcNow;

        return new GatewayConfiguration(
            Guid.CreateVersion7(),
            name,
            providerType,
            priority,
            modelId,
            effortLevel,
            ultraMode,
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
        DateTimeOffset updatedAt) =>
        new(id, name, providerType, priority, modelId, effortLevel, ultraMode, credentials, createdAt, updatedAt);

    public void UpdatePriority(Priority priority)
    {
        Priority = priority;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UpdateModel(string modelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        ModelId = modelId;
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

    public void UpdateCredentials(IReadOnlyDictionary<string, string> credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        Credentials = credentials;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}