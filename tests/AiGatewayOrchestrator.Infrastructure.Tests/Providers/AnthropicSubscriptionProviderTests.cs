using System.Net;
using System.Text;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class AnthropicSubscriptionProviderTests
{
    private static readonly IOptions<AnthropicGatewayOptions> DefaultOptions = Options.Create(new AnthropicGatewayOptions());

    private readonly RecordingHandler _handler = new();
    private readonly AnthropicSubscriptionProvider _provider;

    public AnthropicSubscriptionProviderTests() =>
        _provider = new AnthropicSubscriptionProvider(new HttpClient(_handler), DefaultOptions);

    private static GatewayPrompt CreatePrompt(
        IReadOnlyDictionary<string, string>? credentials = null,
        EffortLevel? effortLevel = null) =>
        new(
            "test prompt",
            [new ChatMessage("system", "be nice"), new ChatMessage("user", "hello")],
            "claude-sonnet-4-5",
            effortLevel ?? EffortLevel.Medium,
            UltraMode: false,
            credentials);

    private static HttpResponseMessage JsonBody(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Theory]
    [InlineData("anthropic-subscription", true)]
    [InlineData("ANTHROPIC-SUBSCRIPTION", true)]
    [InlineData("api-key", false)]
    [InlineData("", false)]
    public void CanHandle_ReturnsExpectedResult(string providerType, bool expected) =>
        Assert.Equal(expected, _provider.CanHandle(providerType));

    private static IReadOnlyDictionary<string, string> TokenCredentials(string token = "oauth-secret-token") =>
        new Dictionary<string, string> { ["oauthAccessToken"] = token };

    [Fact]
    public async Task ListModelsAsync_WithoutCredentials_ReturnsKnownCatalogWithoutHttpCall()
    {
        var models = await _provider.ListModelsAsync(credentials: null);

        Assert.Equal(
            ["claude-fable-5-2", "claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5"],
            models.Select(m => m.Id));
        Assert.Equal("Claude Fable 5.2", models[0].Name);
        Assert.Null(_handler.Request);
    }

    [Theory]
    [InlineData("claude-fable-5-2", true)]
    [InlineData("claude-opus-5-5", true)]
    [InlineData("claude-sonnet-5-5", false)]
    [InlineData("claude-haiku-5-5", false)]
    public async Task ListModelsAsync_WithoutCredentials_UltraModeOnlyForOpusAndFable(string modelId, bool expected)
    {
        var models = await _provider.ListModelsAsync(credentials: null);

        Assert.Equal(expected, models.Single(m => m.Id == modelId).SupportsUltraMode);
    }

    [Theory]
    [InlineData("claude-opus-5-5", true)]
    [InlineData("claude-fable-5-2", true)]
    [InlineData("CLAUDE-OPUS-4-1-20250805", true)]
    [InlineData("claude-sonnet-5-5", false)]
    [InlineData("claude-haiku-5-5", false)]
    [InlineData("", false)]
    public void SupportsUltraMode_TrueOnlyForOpusAndFable(string modelId, bool expected) =>
        Assert.Equal(expected, AnthropicModelCapabilities.SupportsUltraMode(modelId));

    [Fact]
    public async Task ListModelsAsync_WithCredentials_GetsModelsEndpointWithPromptAuthHeaders()
    {
        _handler.NextResponse = JsonBody("{\"data\":[]}");

        await _provider.ListModelsAsync(TokenCredentials("oauth-token-123"));

        var request = _handler.Request!;
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.anthropic.com/v1/models?limit=100", request.RequestUri!.ToString());
        Assert.Equal("Bearer oauth-token-123", request.Headers.Authorization?.ToString());
        Assert.Equal("2023-06-01", request.Headers.GetValues("anthropic-version").Single());
        Assert.Equal("oauth-2025-04-20", request.Headers.GetValues("anthropic-beta").Single());
        Assert.False(request.Headers.Contains("x-api-key"));
    }

    [Fact]
    public async Task ListModelsAsync_WithCredentials_MapsIdDisplayNameAndUltraMode()
    {
        _handler.NextResponse = JsonBody(
            "{\"data\":[" +
            "{\"type\":\"model\",\"id\":\"claude-opus-5-5\",\"display_name\":\"Claude Opus 5.5\"}," +
            "{\"type\":\"model\",\"id\":\"claude-haiku-5-5\",\"display_name\":\"Claude Haiku 5.5\"}," +
            "{\"type\":\"model\",\"id\":\"claude-new-model\"}" +
            "],\"has_more\":false}");

        var models = await _provider.ListModelsAsync(TokenCredentials());

        Assert.Equal(
            [
                new ModelInfo("claude-opus-5-5", "Claude Opus 5.5", SupportsUltraMode: true),
                new ModelInfo("claude-haiku-5-5", "Claude Haiku 5.5", SupportsUltraMode: false),
                new ModelInfo("claude-new-model", "claude-new-model", SupportsUltraMode: false),
            ],
            models);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task ListModelsAsync_WithCredentials_MapsErrorStatusToTypedFailure(HttpStatusCode status)
    {
        _handler.NextResponse = new HttpResponseMessage(status);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.ListModelsAsync(TokenCredentials()));

        Assert.Equal(status, exception.StatusCode);
        Assert.False(exception.IsTimeout);
        Assert.DoesNotContain("oauth-secret-token", exception.Message);
    }

    [Fact]
    public async Task ListModelsAsync_WithCredentials_MapsTimeoutToTypedFailure()
    {
        using var http = new HttpClient(new TimeoutHandler());
        var provider = new AnthropicSubscriptionProvider(http, DefaultOptions);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => provider.ListModelsAsync(TokenCredentials()));

        Assert.True(exception.IsTimeout);
        Assert.Null(exception.StatusCode);
    }

    [Fact]
    public async Task ListModelsAsync_WithCredentials_MapsConnectionFailureWithoutLeakingDetails()
    {
        using var http = new HttpClient(new ThrowingHandler(new HttpRequestException("No such host: secret.internal")));
        var provider = new AnthropicSubscriptionProvider(http, DefaultOptions);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => provider.ListModelsAsync(TokenCredentials()));

        Assert.DoesNotContain("secret.internal", exception.Message);
    }

    [Fact]
    public async Task ListModelsAsync_WithCredentialsMissingToken_ThrowsWithoutHttpCall()
    {
        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.ListModelsAsync(new Dictionary<string, string>()));

        Assert.Contains("oauthAccessToken", exception.Message);
        Assert.Null(_handler.Request);
    }

    [Fact]
    public async Task SendPromptAsync_ErrorStatusCarriesTypedStatusCode()
    {
        _handler.NextResponse = new HttpResponseMessage(HttpStatusCode.Unauthorized);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt(TokenCredentials())));

        Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);
    }

    [Fact]
    public async Task SendPromptAsync_SendsBearerOAuthTokenHeader()
    {
        _handler.NextResponse = JsonBody(
            "{\"model\":\"claude-sonnet-4-5\",\"content\":[{\"type\":\"text\",\"text\":\"hi\"}],\"usage\":{\"output_tokens\":7}}");

        await _provider.SendPromptAsync(CreatePrompt(credentials: new Dictionary<string, string>
        {
            ["oauthAccessToken"] = "oauth-token-123",
        }));

        Assert.Equal("Bearer oauth-token-123", _handler.Request!.Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task SendPromptAsync_SendsAnthropicVersionHeaderAndMessagesUrl()
    {
        _handler.NextResponse = JsonBody(
            "{\"content\":[{\"type\":\"text\",\"text\":\"hi\"}]}");

        await _provider.SendPromptAsync(CreatePrompt(credentials: new Dictionary<string, string>
        {
            ["oauthAccessToken"] = "t",
        }));

        Assert.Equal("https://api.anthropic.com/v1/messages", _handler.Request!.RequestUri!.ToString());
        Assert.Equal("2023-06-01", _handler.Request.Headers.GetValues("anthropic-version").Single());
    }

    [Theory]
    [InlineData("low", "low")]
    [InlineData("medium", "medium")]
    [InlineData("high", "high")]
    [InlineData("max", "max")]
    public async Task SendPromptAsync_MapsEffortLevelToOutputConfig(string effort, string expected)
    {
        _handler.NextResponse = JsonBody(
            "{\"content\":[{\"type\":\"text\",\"text\":\"hi\"}]}");

        await _provider.SendPromptAsync(CreatePrompt(
            credentials: new Dictionary<string, string> { ["oauthAccessToken"] = "t" },
            EffortLevel.From(effort)));

        var body = _handler.Body!;
        Assert.Contains($"\"effort\":\"{expected}\"", body);
        Assert.Contains("\"max_tokens\":8192", body);
    }

    [Fact]
    public async Task SendPromptAsync_ExtractsSystemPromptIntoSystemField()
    {
        _handler.NextResponse = JsonBody(
            "{\"content\":[{\"type\":\"text\",\"text\":\"hi\"}]}");

        await _provider.SendPromptAsync(CreatePrompt(credentials: new Dictionary<string, string>
        {
            ["oauthAccessToken"] = "t",
        }));

        Assert.Contains("\"system\":\"be nice\"", _handler.Body!);
        Assert.DoesNotContain("be nice\"", _handler.Body!.Replace("\"system\":\"be nice\"", ""));
    }

    [Fact]
    public async Task SendPromptAsync_JoinsAllSystemMessagesInOrderIntoSystemField()
    {
        _handler.NextResponse = JsonBody("{\"content\":[{\"type\":\"text\",\"text\":\"hi\"}]}");
        var prompt = CreatePrompt(TokenCredentials()) with
        {
            Messages =
            [
                new ChatMessage("system", "caller prompt"),
                new ChatMessage("system", "failover notice"),
                new ChatMessage("user", "hello"),
            ],
        };

        await _provider.SendPromptAsync(prompt);

        using var body = JsonDocument.Parse(_handler.Body!);
        Assert.Equal("caller prompt\n\nfailover notice", body.RootElement.GetProperty("system").GetString());
        var messages = body.RootElement.GetProperty("messages");
        Assert.Equal(1, messages.GetArrayLength());
        Assert.Equal("user", messages[0].GetProperty("role").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendPromptAsync_BlankText_ThrowsSoTheEngineFailsOver(string text)
    {
        _handler.NextResponse = JsonBody($"{{\"model\":\"m\",\"content\":[{{\"type\":\"text\",\"text\":\"{text}\"}}]}}");

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt(TokenCredentials())));

        Assert.Contains("empty content", exception.Message);
    }

    [Fact]
    public void ProviderType_IsAnthropicSubscription() =>
        Assert.Equal("anthropic-subscription", _provider.ProviderType);

    [Fact]
    public async Task SendPromptAsync_MapsResponseToGatewayResponse()
    {
        _handler.NextResponse = JsonBody(
            "{\"model\":\"claude-sonnet-4-5\",\"content\":[{\"type\":\"text\",\"text\":\"the answer\"}],\"usage\":{\"output_tokens\":42}}");

        var response = await _provider.SendPromptAsync(CreatePrompt(credentials: new Dictionary<string, string>
        {
            ["oauthAccessToken"] = "t",
        }));

        Assert.Equal("the answer", response.Content);
        Assert.Equal("claude-sonnet-4-5", response.ModelUsed);
        Assert.Equal(42, response.TokensUsed);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SendPromptAsync_MapsHttpErrorStatusToProviderFailure(HttpStatusCode status)
    {
        _handler.NextResponse = new HttpResponseMessage(status);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt(credentials: new Dictionary<string, string>
            {
                ["oauthAccessToken"] = "t",
            })));

        Assert.Contains(((int)status).ToString(), exception.Message);
    }

    [Fact]
    public async Task SendPromptAsync_MapsTimeoutToProviderFailure()
    {
        using var http = new HttpClient(new TimeoutHandler());
        var provider = new AnthropicSubscriptionProvider(http, DefaultOptions);

        await Assert.ThrowsAsync<ProviderRequestException>(
            () => provider.SendPromptAsync(CreatePrompt(credentials: new Dictionary<string, string>
            {
                ["oauthAccessToken"] = "t",
            })));
    }

    [Fact]
    public async Task SendPromptAsync_ThrowsWhenOAuthTokenCredentialMissing()
    {
        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt()));

        Assert.Contains("oauthAccessToken", exception.Message);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpResponseMessage? NextResponse { get; set; }
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            if (request.Content is not null)
                Body = await request.Content.ReadAsStringAsync(cancellationToken);

            return NextResponse ?? throw new InvalidOperationException("No response configured");
        }
    }

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(exception);
    }

    private sealed class TimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException("timeout"));
    }

    [Theory]
    [InlineData("""{"input_tokens":3,"cache_read_input_tokens":500,"cache_creation_input_tokens":20,"output_tokens":42}""", 3, 500, 20)]
    [InlineData("""{"output_tokens":42}""", null, null, null)]
    [InlineData("""{"input_tokens":"3","cache_read_input_tokens":null,"cache_creation_input_tokens":-1,"output_tokens":42}""", null, null, null)]
    public async Task SendPromptAsync_ReadsTheReportedUsage(string usage, int? input, int? cacheRead, int? cacheWrite)
    {
        _handler.NextResponse = JsonBody("{\"content\":[{\"type\":\"text\",\"text\":\"hi\"}],\"usage\":" + usage + "}");

        var response = await _provider.SendPromptAsync(CreatePrompt(TokenCredentials()));

        Assert.Equal(new TokenUsage(input, cacheRead, cacheWrite, 42), response.Usage);
    }

    [Fact]
    public async Task SendPromptAsync_NoTextContent_FailureCarriesTheReportedUsage()
    {
        _handler.NextResponse = JsonBody("""{"content":[{"type":"thinking"}],"usage":{"input_tokens":5,"output_tokens":8192}}""");

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(() => _provider.SendPromptAsync(CreatePrompt(TokenCredentials())));

        Assert.Equal(new TokenUsage(5, null, null, 8192), exception.Usage);
    }
}
