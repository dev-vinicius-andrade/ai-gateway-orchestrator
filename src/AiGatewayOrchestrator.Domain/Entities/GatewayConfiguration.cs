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