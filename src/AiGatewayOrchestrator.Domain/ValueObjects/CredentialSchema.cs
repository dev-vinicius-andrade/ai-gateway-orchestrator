using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Domain.ValueObjects;

/// <summary>
/// The credentials a provider type reads, in display order (declared by the provider). Decides
/// which required keys a credentials map lacks and the order stored keys are listed in. Two
/// schemas are equal when they declare the same fields in the same order. Keys compare
/// ordinally, as the stored credentials map does.
/// </summary>
public sealed class CredentialSchema : IEquatable<CredentialSchema>
{
    private CredentialSchema(IReadOnlyList<CredentialField> fields) => Fields = fields;

    /// <summary>No declared fields: every key is optional (unknown provider types).</summary>
    public static CredentialSchema Empty { get; } = new([]);

    public IReadOnlyList<CredentialField> Fields { get; }

    public static CredentialSchema From(IEnumerable<CredentialField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return new([.. fields]);
    }

    /// <summary>Required keys whose value is missing or blank in <paramref name="credentials"/>, in schema order.</summary>
    public IReadOnlyList<string> MissingRequiredKeys(IReadOnlyDictionary<string, string> credentials) =>
        Fields
            .Where(field => field.Required && !HasValue(credentials, field.Key))
            .Select(field => field.Key)
            .ToList();

    /// <summary>
    /// Throws <see cref="InvalidGatewayConfigurationException"/> naming the first required key
    /// (schema order) that is missing or blank.
    /// </summary>
    public void EnsureSatisfiedBy(string providerType, IReadOnlyDictionary<string, string> credentials)
    {
        var missing = MissingRequiredKeys(credentials);
        if (missing.Count == 0)
            return;

        throw InvalidGatewayConfigurationException.MissingRequiredCredential(missing[0], providerType);
    }

    /// <summary>Declared keys first in schema order, then every other key alphabetically.</summary>
    public IReadOnlyList<string> OrderKeys(IEnumerable<string> keys) =>
        keys
            .Distinct(StringComparer.Ordinal)
            .OrderBy(SchemaRank)
            .ThenBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ThenBy(key => key, StringComparer.Ordinal)
            .ToList();

    public bool Equals(CredentialSchema? other) =>
        other is not null && Fields.SequenceEqual(other.Fields);

    public override bool Equals(object? obj) => Equals(obj as CredentialSchema);

    public override int GetHashCode() =>
        Fields.Aggregate(0, (hash, field) => HashCode.Combine(hash, field));

    private int SchemaRank(string key)
    {
        var index = Fields.Select(field => field.Key).ToList().IndexOf(key);
        return index < 0 ? Fields.Count : index;
    }

    private static bool HasValue(IReadOnlyDictionary<string, string> credentials, string key) =>
        credentials.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value);
}
