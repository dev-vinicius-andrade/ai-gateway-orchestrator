using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

/// <summary>Per-key credential updates: remove first, then set non-blank values; blank keeps the stored value.</summary>
public sealed class GatewayConfigurationCredentialsTests
{
    private static readonly DateTimeOffset Stamp = DateTimeOffset.UtcNow.AddDays(-1);

    private static GatewayConfiguration Stored(params (string Key, string Value)[] credentials) =>
        GatewayConfiguration.Rehydrate(
            Guid.CreateVersion7(), "gw", "api-key", Priority.From(1), "m", EffortLevel.Medium, ultraMode: false,
            credentials.ToDictionary(entry => entry.Key, entry => entry.Value), Stamp, Stamp);

    private static Dictionary<string, string> Map(params (string Key, string Value)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => entry.Value);

    [Fact]
    public void Revise_NonBlankValue_ReplacesThatKeyOnly()
    {
        var configuration = Stored(("baseUrl", "https://old"), ("apiKey", "old-key"));

        configuration.ReviseCredentials([], Map(("apiKey", "new-key")));

        Assert.Equal(Map(("baseUrl", "https://old"), ("apiKey", "new-key")), configuration.Credentials);
        Assert.True(configuration.UpdatedAt > Stamp);
    }

    [Fact]
    public void Revise_BlankValue_KeepsTheStoredValue()
    {
        var configuration = Stored(("apiKey", "old-key"));

        configuration.ReviseCredentials([], Map(("apiKey", "  "), ("other", "")));

        Assert.Equal(Map(("apiKey", "old-key")), configuration.Credentials);
        Assert.Equal(Stamp, configuration.UpdatedAt);
    }

    [Fact]
    public void Revise_NewKey_IsAdded()
    {
        var configuration = Stored(("apiKey", "k"));

        configuration.ReviseCredentials([], Map(("custom", "v")));

        Assert.Equal(Map(("apiKey", "k"), ("custom", "v")), configuration.Credentials);
    }

    [Fact]
    public void Revise_RemovedKey_IsDeleted_AndUnknownRemovalsAreIgnored()
    {
        var configuration = Stored(("baseUrl", "https://x"), ("apiKey", "k"));

        configuration.ReviseCredentials(["baseUrl", "not-stored"], Map());

        Assert.Equal(Map(("apiKey", "k")), configuration.Credentials);
        Assert.True(configuration.UpdatedAt > Stamp);
    }

    [Fact]
    public void Revise_RemoveAndSetTheSameKey_SetWins()
    {
        var configuration = Stored(("apiKey", "old"));

        configuration.ReviseCredentials(["apiKey"], Map(("apiKey", "new")));

        Assert.Equal(Map(("apiKey", "new")), configuration.Credentials);
    }

    [Fact]
    public void Revise_NothingToDo_KeepsEverythingAndTheTimestamp()
    {
        var configuration = Stored(("apiKey", "k"));
        var before = configuration.Credentials;

        configuration.ReviseCredentials([], Map());

        Assert.Same(before, configuration.Credentials);
        Assert.Equal(Stamp, configuration.UpdatedAt);
    }

    [Fact]
    public void Revise_NullArguments_Throw()
    {
        var configuration = Stored();

        Assert.Throws<ArgumentNullException>(() => configuration.ReviseCredentials(null!, Map()));
        Assert.Throws<ArgumentNullException>(() => configuration.ReviseCredentials([], null!));
    }

    [Fact]
    public void MergeCredentials_DoesNotChangeTheCurrentMap()
    {
        var current = Map(("apiKey", "k"), ("baseUrl", "https://x"));

        var merged = GatewayConfiguration.MergeCredentials(current, ["baseUrl"], Map(("apiKey", "k2")));

        Assert.Equal(Map(("apiKey", "k2")), merged);
        Assert.Equal(Map(("apiKey", "k"), ("baseUrl", "https://x")), current);
    }
}
