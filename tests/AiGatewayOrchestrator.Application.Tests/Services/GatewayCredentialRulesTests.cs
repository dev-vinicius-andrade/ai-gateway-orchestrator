using System.Net;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Application.Tests.Services.Health;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

/// <summary>
/// Credential schema rules of <see cref="GatewayConfigurationApplicationService"/>: required keys on
/// create and update, per-key update merge, credential keys and baseUrl in responses, and the model
/// preview with unsaved credentials.
/// </summary>
public sealed class GatewayCredentialRulesTests
{
    private const string Secret = "sk-secret-value-123";

    private static readonly CredentialField[] ApiKeyFields =
    [
        new("baseUrl", Required: true, Secret: false, "https://api.openai.com", "Base URL."),
        new("apiKey", Required: true, Secret: true, "sk-...", "Key."),
    ];

    private static readonly CredentialField[] AnthropicApiKeyFields =
    [
        new("apiKey", Required: true, Secret: true, "sk-ant-api03-...", "Key."),
        new("baseUrl", Required: false, Secret: false, "https://api.anthropic.com", "Base URL."),
    ];

    private static readonly CredentialField[] SubscriptionFields =
    [
        new("oauthAccessToken", Required: true, Secret: true, "sk-ant-oat01-...", "Token."),
    ];

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly List<IGatewayProvider> _providers = [];

    public GatewayCredentialRulesTests() =>
        _repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.ArgAt<GatewayConfiguration>(0));

    private GatewayConfigurationApplicationService CreateSut() =>
        new(_repository, _providers, TestProviderTypePolicies.Create(providers: _providers), Substitute.For<IModelCatalogCache>(), TestHealthTrackers.AllUp());

    private IGatewayProvider AddProvider(string providerType, IReadOnlyList<CredentialField> fields)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.ProviderType.Returns(providerType);
        provider.CanHandle(providerType).Returns(true);
        provider.CredentialFields.Returns(fields);
        _providers.Add(provider);
        return provider;
    }

    private static Dictionary<string, string> Map(params (string Key, string Value)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => entry.Value);

    private static CreateGatewayConfigurationRequest CreateRequest(string providerType, Dictionary<string, string> credentials) => new()
    {
        Name = "gw",
        ProviderType = providerType,
        Priority = 1,
        ModelId = "m",
        Credentials = credentials,
    };

    private GatewayConfiguration Store(string providerType, params (string Key, string Value)[] credentials)
    {
        var configuration = GatewayConfiguration.Create(
            "gw", providerType, Priority.From(1), "m", EffortLevel.Medium, ultraMode: false, Map(credentials));
        _repository.GetByIdAsync(configuration.Id, Arg.Any<CancellationToken>()).Returns(configuration);
        return configuration;
    }

    private static IReadOnlyList<ModelInfo> Models(string id) => [new ModelInfo(id, id, false)];

    // ---- required keys on create ----------------------------------------------------------

    [Fact]
    public async Task Create_MissingRequiredKey_ThrowsNamingKeyAndType_AndDoesNotSave()
    {
        AddProvider("api-key", ApiKeyFields);

        var ex = await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(
            () => CreateSut().CreateAsync(CreateRequest("api-key", Map(("baseUrl", "https://x")))));

        Assert.Equal("Missing required credential 'apiKey' for provider type 'api-key'.", ex.Message);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Create_BlankRequiredKey_Throws()
    {
        AddProvider("api-key", ApiKeyFields);

        var ex = await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(
            () => CreateSut().CreateAsync(CreateRequest("api-key", Map(("baseUrl", "  "), ("apiKey", Secret)))));

        Assert.Equal("Missing required credential 'baseUrl' for provider type 'api-key'.", ex.Message);
        Assert.DoesNotContain(Secret, ex.Message);
    }

    [Fact]
    public async Task Create_RequiredKeysPresent_StoresUnknownKeysToo()
    {
        AddProvider("anthropic-api-key", AnthropicApiKeyFields);

        var result = await CreateSut().CreateAsync(CreateRequest("anthropic-api-key", Map(("apiKey", Secret), ("extra", "x"))));

        Assert.Equal(["apiKey", "extra"], result.CredentialKeys);
        await _repository.Received(1).AddAsync(
            Arg.Is<GatewayConfiguration>(c => c.Credentials["extra"] == "x" && c.Credentials["apiKey"] == Secret),
            Arg.Any<CancellationToken>());
    }

    // ---- per-key update merge and required keys on update ---------------------------------

    [Fact]
    public async Task Update_OmittedCredentials_KeepsEverything()
    {
        AddProvider("api-key", ApiKeyFields);
        var configuration = Store("api-key", ("baseUrl", "https://x"), ("apiKey", Secret));

        await CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest { Name = "renamed" });

        Assert.Equal(Map(("baseUrl", "https://x"), ("apiKey", Secret)), configuration.Credentials);
    }

    [Fact]
    public async Task Update_EmptyCredentials_KeepsEverything()
    {
        AddProvider("api-key", ApiKeyFields);
        var configuration = Store("api-key", ("baseUrl", "https://x"), ("apiKey", Secret));

        await CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest { Credentials = [] });

        Assert.Equal(Map(("baseUrl", "https://x"), ("apiKey", Secret)), configuration.Credentials);
        await _repository.Received(1).UpdateAsync(configuration, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_BlankValueKeeps_ValueReplaces()
    {
        AddProvider("api-key", ApiKeyFields);
        var configuration = Store("api-key", ("baseUrl", "https://x"), ("apiKey", Secret));

        var result = await CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest
        {
            Credentials = Map(("baseUrl", "https://y"), ("apiKey", "")),
        });

        Assert.Equal(Map(("baseUrl", "https://y"), ("apiKey", Secret)), configuration.Credentials);
        Assert.Equal("https://y", result.BaseUrl);
    }

    [Fact]
    public async Task Update_RemoveOptionalKey_DeletesIt()
    {
        AddProvider("anthropic-api-key", AnthropicApiKeyFields);
        var configuration = Store("anthropic-api-key", ("apiKey", Secret), ("baseUrl", "https://compat"));

        var result = await CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest
        {
            RemoveCredentialKeys = ["baseUrl"],
        });

        Assert.Equal(Map(("apiKey", Secret)), configuration.Credentials);
        Assert.Null(result.BaseUrl);
        Assert.Equal(["apiKey"], result.CredentialKeys);
    }

    [Fact]
    public async Task Update_RemoveRequiredKeyWithoutSettingIt_ThrowsAndDoesNotSave()
    {
        AddProvider("api-key", ApiKeyFields);
        var configuration = Store("api-key", ("baseUrl", "https://x"), ("apiKey", Secret));

        var ex = await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(
            () => CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest { RemoveCredentialKeys = ["apiKey"] }));

        Assert.Equal("Missing required credential 'apiKey' for provider type 'api-key'.", ex.Message);
        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task Update_RemoveRequiredKeyAndSetItAgain_Succeeds()
    {
        AddProvider("api-key", ApiKeyFields);
        var configuration = Store("api-key", ("baseUrl", "https://x"), ("apiKey", Secret));

        await CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest
        {
            RemoveCredentialKeys = ["apiKey"],
            Credentials = Map(("apiKey", "rotated")),
        });

        Assert.Equal("rotated", configuration.Credentials["apiKey"]);
    }

    [Fact]
    public async Task Update_StoredGatewayAlreadyMissingARequiredKey_ThrowsUntilItIsFilledIn()
    {
        AddProvider("api-key", ApiKeyFields);
        var configuration = Store("api-key", ("apiKey", Secret));

        await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(
            () => CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest { Name = "renamed" }));
        var result = await CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest
        {
            Credentials = Map(("baseUrl", "https://x")),
        });

        Assert.Equal("https://x", result.BaseUrl);
    }

    [Fact]
    public async Task Update_TypeWithoutProvider_KeepsItsCurrentBehaviour()
    {
        var configuration = Store("legacy-type", ("token", Secret));

        var result = await CreateSut().UpdateAsync(configuration.Id, new UpdateGatewayConfigurationRequest
        {
            RemoveCredentialKeys = ["token"],
        });

        Assert.Empty(configuration.Credentials);
        Assert.Empty(result.CredentialKeys);
    }

    // ---- response credentialKeys and baseUrl ---------------------------------------------

    [Fact]
    public async Task Response_ListsKeysInSchemaOrderThenAlphabetically_WithoutValues()
    {
        AddProvider("api-key", ApiKeyFields);
        var configuration = Store("api-key", ("zeta", "z"), ("apiKey", Secret), ("alpha", "a"), ("baseUrl", "https://gw.example"));

        var result = await CreateSut().GetByIdAsync(configuration.Id);

        Assert.Equal(["baseUrl", "apiKey", "alpha", "zeta"], result.CredentialKeys);
        Assert.Equal("https://gw.example", result.BaseUrl);
    }

    [Fact]
    public async Task Response_WithoutBaseUrl_HasNullBaseUrl()
    {
        AddProvider("anthropic-subscription", SubscriptionFields);
        var configuration = Store("anthropic-subscription", ("oauthAccessToken", Secret));

        var result = await CreateSut().GetByIdAsync(configuration.Id);

        Assert.Null(result.BaseUrl);
        Assert.Equal(["oauthAccessToken"], result.CredentialKeys);
    }

    // ---- model preview -------------------------------------------------------------------

    [Fact]
    public async Task Preview_CreateMode_ListsWithTheGivenCredentials()
    {
        var provider = AddProvider("api-key", ApiKeyFields);
        var given = Map(("baseUrl", "https://ghost.example"), ("apiKey", Secret));
        provider.ListModelsAsync(Arg.Is<IReadOnlyDictionary<string, string>>(c => c.Count == 2 && c["apiKey"] == Secret && c["baseUrl"] == "https://ghost.example"), Arg.Any<CancellationToken>())
            .Returns(Models("gpt-x"));

        var result = await CreateSut().PreviewModelsAsync("api-key", new PreviewModelsRequest { Credentials = given });

        Assert.Equal("gpt-x", Assert.Single(result).Id);
        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Preview_GatewayId_UsesStoredCredentialsOverriddenByNonBlankOnes()
    {
        var provider = AddProvider("api-key", ApiKeyFields);
        var configuration = Store("api-key", ("baseUrl", "https://old.example"), ("apiKey", Secret));
        provider.ListModelsAsync(Arg.Is<IReadOnlyDictionary<string, string>>(c => c["apiKey"] == Secret && c["baseUrl"] == "https://new.example"), Arg.Any<CancellationToken>())
            .Returns(Models("gpt-y"));

        var result = await CreateSut().PreviewModelsAsync("api-key", new PreviewModelsRequest
        {
            GatewayId = configuration.Id,
            Credentials = Map(("baseUrl", "https://new.example"), ("apiKey", "  ")),
        });

        Assert.Equal("gpt-y", Assert.Single(result).Id);
        Assert.Equal("https://old.example", configuration.Credentials["baseUrl"]);
        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task Preview_UnknownGateway_ThrowsNotFound()
    {
        AddProvider("api-key", ApiKeyFields);

        await Assert.ThrowsAsync<GatewayNotFoundException>(
            () => CreateSut().PreviewModelsAsync("api-key", new PreviewModelsRequest { GatewayId = Guid.CreateVersion7() }));
    }

    [Fact]
    public async Task Preview_GatewayOfAnotherProviderType_ThrowsInvalidConfiguration()
    {
        var provider = AddProvider("api-key", ApiKeyFields);
        AddProvider("anthropic-api-key", AnthropicApiKeyFields);
        var configuration = Store("anthropic-api-key", ("apiKey", Secret));

        var ex = await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(
            () => CreateSut().PreviewModelsAsync("api-key", new PreviewModelsRequest { GatewayId = configuration.Id }));

        Assert.Contains("'anthropic-api-key'", ex.Message);
        Assert.Contains("'api-key'", ex.Message);
        await provider.DidNotReceiveWithAnyArgs().ListModelsAsync(default, default);
    }

    [Fact]
    public async Task Preview_UnknownProviderType_ThrowsNoProvider()
    {
        await Assert.ThrowsAsync<NoGatewayProviderFoundException>(
            () => CreateSut().PreviewModelsAsync("nope", new PreviewModelsRequest()));
    }

    [Fact]
    public async Task Preview_Subscription_ReturnsTheBuiltInListWithoutSendingTheToken()
    {
        var provider = AddProvider("anthropic-subscription", SubscriptionFields);
        provider.ListModelsAsync(null, Arg.Any<CancellationToken>()).Returns(Models("claude-opus-5-5"));

        var result = await CreateSut().PreviewModelsAsync("anthropic-subscription", new PreviewModelsRequest
        {
            Credentials = Map(("oauthAccessToken", Secret)),
        });

        Assert.Equal("claude-opus-5-5", Assert.Single(result).Id);
        await provider.DidNotReceive().ListModelsAsync(Arg.Is<IReadOnlyDictionary<string, string>?>(c => c != null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Preview_Subscription_WithoutToken_StillReturnsTheBuiltInList()
    {
        var provider = AddProvider("anthropic-subscription", SubscriptionFields);
        provider.ListModelsAsync(null, Arg.Any<CancellationToken>()).Returns(Models("claude-opus-5-5"));

        var result = await CreateSut().PreviewModelsAsync("anthropic-subscription", new PreviewModelsRequest());

        Assert.Single(result);
    }

    [Fact]
    public async Task Preview_MissingRequiredKeys_ThrowsNamingThemWithoutCallingTheProvider()
    {
        var provider = AddProvider("api-key", ApiKeyFields);

        var ex = await Assert.ThrowsAsync<InvalidGatewayConfigurationException>(
            () => CreateSut().PreviewModelsAsync("api-key", new PreviewModelsRequest { Credentials = Map(("apiKey", "  ")) }));

        Assert.Equal("Fill in baseUrl and apiKey to list models.", ex.Message);
        await provider.DidNotReceiveWithAnyArgs().ListModelsAsync(default, default);
    }

    [Fact]
    public async Task Preview_OptionalKeyMissing_StillLists()
    {
        var provider = AddProvider("anthropic-api-key", AnthropicApiKeyFields);
        provider.ListModelsAsync(Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>()).Returns(Models("claude"));

        var result = await CreateSut().PreviewModelsAsync("anthropic-api-key", new PreviewModelsRequest { Credentials = Map(("apiKey", Secret)) });

        Assert.Single(result);
    }

    [Fact]
    public async Task Preview_ProviderFailure_Propagates()
    {
        var provider = AddProvider("api-key", ApiKeyFields);
        provider.ListModelsAsync(Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TestProviderException("API key gateway returned 401 (Unauthorized)", HttpStatusCode.Unauthorized));

        await Assert.ThrowsAsync<TestProviderException>(() => CreateSut().PreviewModelsAsync("api-key", new PreviewModelsRequest
        {
            Credentials = Map(("baseUrl", "https://x"), ("apiKey", Secret)),
        }));
    }

    private sealed class TestProviderException(string message, HttpStatusCode? statusCode = null)
        : GatewayProviderException(message, statusCode);
}
