using System.Net;
using System.Text;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Providers;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class AnthropicSubscriptionProviderTests
{
    private readonly RecordingHandler _handler = new();
    private readonly AnthropicSubscriptionProvider _provider;

    public AnthropicSubscriptionProviderTests() =>
        _provider = new AnthropicSubscriptionProvider(new HttpClient(_handler));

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

    [Fact]
    public async Task ListModelsAsync_ReturnsKnownAnthropicModels()
    {
        var models = await _provider.ListModelsAsync();

        Assert.Equal(3, models.Count);
        Assert.Contains(models, m => m.Id == "claude-sonnet-4-5");
        Assert.Contains(models, m => m.Id == "claude-opus-4-5");
        Assert.Contains(models, m => m.Id == "claude-haiku-4-5");
    }

    [Fact]
    public async Task ListModelsAsync_OpusSupportsUltraMode()
    {
        var models = await _provider.ListModelsAsync();

        Assert.True(models.First(m => m.Id == "claude-opus-4-5").SupportsUltraMode);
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
        var provider = new AnthropicSubscriptionProvider(http);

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

    private sealed class TimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException("timeout"));
    }
}