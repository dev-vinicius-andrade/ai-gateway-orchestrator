using System.Net;
using System.Text;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class AnthropicApiKeyProviderTests
{
    private readonly RecordingHandler _handler = new();
    private readonly AnthropicApiKeyProvider _provider;

    public AnthropicApiKeyProviderTests() =>
        _provider = new AnthropicApiKeyProvider(new HttpClient(_handler), Options.Create(new AnthropicGatewayOptions()));

    private static IReadOnlyDictionary<string, string> KeyCredentials(string key = "sk-ant-api-test") =>
        new Dictionary<string, string> { ["apiKey"] = key };

    private static GatewayPrompt CreatePrompt(IReadOnlyDictionary<string, string>? credentials) =>
        new("test prompt", [new ChatMessage("user", "hello")], "claude-sonnet-5-5", EffortLevel.Medium, UltraMode: false, credentials);

    private static HttpResponseMessage JsonBody(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Theory]
    [InlineData("anthropic-api-key", true)]
    [InlineData("ANTHROPIC-API-KEY", true)]
    [InlineData("anthropic-subscription", false)]
    [InlineData("api-key", false)]
    public void CanHandle_ReturnsExpectedResult(string providerType, bool expected) =>
        Assert.Equal(expected, _provider.CanHandle(providerType));

    [Fact]
    public async Task SendPromptAsync_SendsKeyAsXApiKeyWithoutBearerOrOAuthBeta()
    {
        _handler.NextResponse = JsonBody("{\"model\":\"claude-sonnet-5-5\",\"content\":[{\"type\":\"text\",\"text\":\"hi\"}],\"usage\":{\"output_tokens\":3}}");

        var response = await _provider.SendPromptAsync(CreatePrompt(KeyCredentials()));

        var request = _handler.Request!;
        Assert.Equal("https://api.anthropic.com/v1/messages", request.RequestUri!.ToString());
        Assert.Equal("sk-ant-api-test", request.Headers.GetValues("x-api-key").Single());
        Assert.Null(request.Headers.Authorization);
        Assert.False(request.Headers.Contains("anthropic-beta"));
        Assert.Equal("hi", response.Content);
    }

    [Fact]
    public async Task ListModelsAsync_WithCredentials_UsesXApiKey()
    {
        _handler.NextResponse = JsonBody("{\"data\":[{\"id\":\"claude-opus-5-5\",\"display_name\":\"Claude Opus 5.5\"}]}");

        var models = await _provider.ListModelsAsync(KeyCredentials("models-key"));

        Assert.Equal("models-key", _handler.Request!.Headers.GetValues("x-api-key").Single());
        Assert.Equal("claude-opus-5-5", models.Single().Id);
    }

    [Fact]
    public async Task SendPromptAsync_WithoutApiKey_ThrowsWithoutCallingAnthropic()
    {
        var ex = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt(new Dictionary<string, string> { ["oauthAccessToken"] = "x" })));

        Assert.Contains("'apiKey'", ex.Message);
        Assert.Null(_handler.Request);
    }

    [Fact]
    public async Task SendPromptAsync_WithBaseUrl_PostsThereWithKeyInBothHeaders()
    {
        _handler.NextResponse = JsonBody("{\"content\":[{\"type\":\"text\",\"text\":\"hi\"}]}");
        var credentials = new Dictionary<string, string> { ["apiKey"] = "third-party-key", ["baseUrl"] = "https://ghostcli.example/" };

        await _provider.SendPromptAsync(CreatePrompt(credentials));

        var request = _handler.Request!;
        Assert.Equal("https://ghostcli.example/v1/messages", request.RequestUri!.ToString());
        Assert.Equal("third-party-key", request.Headers.GetValues("x-api-key").Single());
        Assert.Equal("Bearer third-party-key", request.Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task ListModelsAsync_WithBaseUrl_ListsThere()
    {
        _handler.NextResponse = JsonBody("{\"data\":[{\"id\":\"claude-fable-5.2\"}]}");
        var credentials = new Dictionary<string, string> { ["apiKey"] = "third-party-key", ["baseUrl"] = "https://ghostcli.example" };

        var models = await _provider.ListModelsAsync(credentials);

        Assert.Equal("https://ghostcli.example/v1/models?limit=100", _handler.Request!.RequestUri!.ToString());
        Assert.Equal("claude-fable-5.2", models.Single().Id);
    }

    [Fact]
    public async Task SendPromptAsync_InvalidBaseUrl_ThrowsWithoutCallingAnyone()
    {
        var credentials = new Dictionary<string, string> { ["apiKey"] = "third-party-key", ["baseUrl"] = "ghostcli.example" };

        var ex = await Assert.ThrowsAsync<ProviderRequestException>(() => _provider.SendPromptAsync(CreatePrompt(credentials)));

        Assert.Contains("'baseUrl'", ex.Message);
        Assert.DoesNotContain("third-party-key", ex.Message);
        Assert.Null(_handler.Request);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpResponseMessage? NextResponse { get; set; }
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(NextResponse ?? throw new InvalidOperationException("No response configured"));
        }
    }
}
