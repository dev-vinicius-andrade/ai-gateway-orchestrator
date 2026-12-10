using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class CredentialSchemaTests
{
    // Same shape as the api-key provider: baseUrl then apiKey, both required, plus one optional key.
    private static readonly CredentialSchema Schema = CredentialSchema.From(
    [
        new CredentialField("baseUrl", Required: true, Secret: false, "https://api.openai.com", "Base URL."),
        new CredentialField("apiKey", Required: true, Secret: true, "sk-...", "Key."),
        new CredentialField("region", Required: false, Secret: false, "eu", "Region."),
    ]);

    private static Dictionary<string, string> Map(params (string Key, string Value)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => entry.Value);

    [Fact]
    public void MissingRequiredKeys_ListsMissingAndBlankRequiredKeysInSchemaOrder()
    {
        var missing = Schema.MissingRequiredKeys(Map(("apiKey", "   "), ("other", "x")));

        Assert.Equal(["baseUrl", "apiKey"], missing);
    }

    [Fact]
    public void MissingRequiredKeys_IgnoresOptionalKeys()
    {
        Assert.Empty(Schema.MissingRequiredKeys(Map(("baseUrl", "https://x"), ("apiKey", "k"))));
    }

    [Fact]
    public void EnsureSatisfiedBy_NamesTheFirstMissingRequiredKeyAndTheProviderType()
    {
        var ex = Assert.Throws<InvalidGatewayConfigurationException>(
            () => Schema.EnsureSatisfiedBy("api-key", Map(("baseUrl", "https://x"))));

        Assert.Equal("Missing required credential 'apiKey' for provider type 'api-key'.", ex.Message);
    }

    [Fact]
    public void EnsureSatisfiedBy_AllRequiredKeysPresent_DoesNotThrow()
    {
        Schema.EnsureSatisfiedBy("api-key", Map(("baseUrl", "https://x"), ("apiKey", "k"), ("unknown", "kept")));
    }

    [Fact]
    public void Empty_RequiresNothing()
    {
        CredentialSchema.Empty.EnsureSatisfiedBy("legacy", Map());

        Assert.Empty(CredentialSchema.Empty.Fields);
    }

    [Fact]
    public void OrderKeys_PutsSchemaKeysFirstInSchemaOrderThenOthersAlphabetically()
    {
        var ordered = Schema.OrderKeys(["zeta", "apiKey", "Alpha", "region", "baseUrl", "beta"]);

        Assert.Equal(["baseUrl", "apiKey", "region", "Alpha", "beta", "zeta"], ordered);
    }

    [Fact]
    public void OrderKeys_EmptySchema_IsAlphabetical()
    {
        Assert.Equal(["apiKey", "baseUrl"], CredentialSchema.Empty.OrderKeys(["baseUrl", "apiKey"]));
    }

    [Fact]
    public void Equality_ComparesTheFieldsInOrder()
    {
        CredentialField[] fields = [new("a", true, true, "e", "d"), new("b", false, false, "e", "d")];

        Assert.Equal(CredentialSchema.From(fields), CredentialSchema.From(fields.ToList()));
        Assert.Equal(CredentialSchema.From(fields).GetHashCode(), CredentialSchema.From(fields.ToList()).GetHashCode());
        Assert.NotEqual(CredentialSchema.From(fields), CredentialSchema.From(fields.Reverse()));
        Assert.Equal(CredentialSchema.Empty, CredentialSchema.From([]));
    }

    [Theory]
    [InlineData(new[] { "apiKey" }, "Fill in apiKey to list models.")]
    [InlineData(new[] { "apiKey", "baseUrl" }, "Fill in apiKey and baseUrl to list models.")]
    [InlineData(new[] { "a", "b", "c" }, "Fill in a, b and c to list models.")]
    public void MissingCredentialsForModelListing_NamesTheKeys(string[] keys, string expected)
    {
        Assert.Equal(expected, InvalidGatewayConfigurationException.MissingCredentialsForModelListing(keys).Message);
    }
}
