using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class GatewayCompatibilityEndpointTests
{
    private const string Route = "/api/gateway-configurations";
    private const string Key = "sk-third-party-secret-42";
    private const string BaseUrl = "https://ghostcli.example";

    private static GatewayConfiguration Gateway(string providerType, string name = "ghost-cli", int priority = 3) =>
        GatewayConfiguration.Create(
            name,
            providerType,
            Priority.From(priority),
            "claude-fable-5.2",
            EffortLevel.High,
            ultraMode: true,
            new Dictionary<string, string> { ["baseUrl"] = BaseUrl, ["apiKey"] = Key, ["oauthAccessToken"] = Key });

    private static GatewayApiFactory CreateFactory(ThirdPartyServiceHandler handler, GatewayConfiguration gateway)
    {
        var factory = new GatewayApiFactory { UpstreamHandler = handler };
        factory.Repository.GetByIdAsync(gateway.Id, Arg.Any<CancellationToken>()).Returns(gateway);
        return factory;
    }

    [Fact]
    public async Task Compatibility_ApiKeyGatewaySpeakingAnthropic_Returns200ConvertibleWithEveryCheck()
    {
        var gateway = Gateway("api-key");
        using var factory = CreateFactory(new ThirdPartyServiceHandler(), gateway);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync($"{Route}/{gateway.Id}/compatibility", content: null);

        var raw = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(Key, raw);
        using var body = JsonDocument.Parse(raw);
        var root = body.RootElement;
        Assert.Equal(gateway.Id, root.GetProperty("gatewayId").GetGuid());
        Assert.Equal("ghost-cli", root.GetProperty("gatewayName").GetString());
        Assert.Equal("api-key", root.GetProperty("providerType").GetString());
        Assert.Equal(BaseUrl, root.GetProperty("baseUrl").GetString());
        Assert.Equal("claude-fable-5.2", root.GetProperty("modelId").GetString());
        Assert.True(root.TryGetProperty("checkedAt", out _));

        var checks = root.GetProperty("checks").EnumerateArray().ToList();
        Assert.Equal(["openai-chat", "anthropic-messages", "anthropic-stream"], checks.Select(check => check.GetProperty("id").GetString()));
        Assert.All(checks, check =>
        {
            Assert.Equal("passed", check.GetProperty("outcome").GetString());
            Assert.Equal(200, check.GetProperty("httpStatus").GetInt32());
            Assert.True(check.GetProperty("durationMs").GetInt64() >= 0);
            Assert.True(check.TryGetProperty("label", out _));
            Assert.True(check.TryGetProperty("detail", out _));
        });

        var claudeCode = root.GetProperty("claudeCode");
        Assert.Equal("convertible", claudeCode.GetProperty("verdict").GetString());
        Assert.False(string.IsNullOrWhiteSpace(claudeCode.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task Compatibility_AnthropicGatewayWithFailingStream_ReportsUnsupportedWithMaskedDetail()
    {
        var gateway = Gateway("anthropic-api-key");
        var handler = new ThirdPartyServiceHandler { StreamStatus = HttpStatusCode.NotFound };
        using var factory = CreateFactory(handler, gateway);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync($"{Route}/{gateway.Id}/compatibility", content: null);

        var raw = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(Key, raw);
        using var body = JsonDocument.Parse(raw);
        var checks = body.RootElement.GetProperty("checks");
        Assert.Equal("skipped", checks[0].GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, checks[0].GetProperty("httpStatus").ValueKind);
        Assert.Equal(0, checks[0].GetProperty("durationMs").GetInt64());
        Assert.Equal("failed", checks[2].GetProperty("outcome").GetString());
        Assert.Equal(404, checks[2].GetProperty("httpStatus").GetInt32());
        Assert.Equal("HTTP 404: not_found_error: model not found for ***", checks[2].GetProperty("detail").GetString());
        Assert.Equal("unsupported", body.RootElement.GetProperty("claudeCode").GetProperty("verdict").GetString());
        Assert.All(handler.Requests, request => Assert.StartsWith(BaseUrl, request));
    }

    [Fact]
    public async Task Compatibility_UnknownGateway_Returns404ProblemDetails()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync($"{Route}/{Guid.CreateVersion7()}/compatibility", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(404, body.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task ClaudeCodeCopy_ApiKeySource_Returns201WithLocationAndSavesTheCopyLast()
    {
        var source = Gateway("api-key");
        using var factory = CreateFactory(new ThirdPartyServiceHandler(), source);
        factory.AddProvider("anthropic-api-key");
        factory.UseConfigurations(Gateway("anthropic-subscription", "home", 1), source);
        GatewayConfiguration? added = null;
        factory.Repository.AddAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => added = callInfo.ArgAt<GatewayConfiguration>(0));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync($"{Route}/{source.Id}/claude-code-copy", content: null);

        var raw = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(added);
        Assert.Equal($"/api/gateway-configurations/{added!.Id}", response.Headers.Location?.ToString());
        Assert.DoesNotContain(Key, raw);
        using var body = JsonDocument.Parse(raw);
        Assert.Equal(added.Id, body.RootElement.GetProperty("id").GetGuid());
        Assert.Equal("ghost-cli (Claude Code)", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("anthropic-api-key", body.RootElement.GetProperty("providerType").GetString());
        Assert.Equal(4, body.RootElement.GetProperty("priority").GetInt32());
        Assert.Equal("claude-fable-5.2", body.RootElement.GetProperty("modelId").GetString());
        Assert.Equal("high", body.RootElement.GetProperty("effortLevel").GetString());
        Assert.True(body.RootElement.GetProperty("ultraMode").GetBoolean());
        Assert.Equal(new Dictionary<string, string> { ["baseUrl"] = BaseUrl, ["apiKey"] = Key }, added.Credentials);
    }

    [Fact]
    public async Task ClaudeCodeCopy_NonApiKeySource_Returns400AndDoesNotSave()
    {
        var source = Gateway("anthropic-subscription");
        using var factory = CreateFactory(new ThirdPartyServiceHandler(), source);
        factory.AddProvider("anthropic-api-key");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync($"{Route}/{source.Id}/claude-code-copy", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Only api-key gateways can be copied as anthropic-api-key gateways.", body.RootElement.GetProperty("detail").GetString());
        await factory.Repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ClaudeCodeCopy_UnknownSource_Returns404()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("anthropic-api-key");
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync($"{Route}/{Guid.CreateVersion7()}/claude-code-copy", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await factory.Repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    /// <summary>A third-party service that speaks both OpenAI chat completions and the Anthropic Messages API.</summary>
    private sealed class ThirdPartyServiceHandler : HttpMessageHandler
    {
        private readonly List<string> _requests = [];

        public HttpStatusCode StreamStatus { get; init; } = HttpStatusCode.OK;

        public IReadOnlyList<string> Requests
        {
            get
            {
                lock (_requests)
                    return [.. _requests];
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_requests)
                _requests.Add(request.RequestUri!.ToString());
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();

            if (request.RequestUri!.AbsolutePath.EndsWith("/chat/completions", StringComparison.Ordinal))
                return Json(HttpStatusCode.OK, """{"choices":[{"message":{"role":"assistant","content":"ok"}}]}""");

            return body["stream"] is null ? Json(HttpStatusCode.OK, """{"type":"message","content":[{"type":"text","text":"ok"}]}""") : Stream();
        }

        private HttpResponseMessage Stream() => StreamStatus == HttpStatusCode.OK
            ? new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "event: message_start\ndata: {\"type\":\"message_start\",\"message\":{}}\n\n" +
                    "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"ok\"}}\n\n" +
                    "event: message_stop\ndata: {\"type\":\"message_stop\"}\n\n",
                    Encoding.UTF8,
                    "text/event-stream"),
            }
            : Json(StreamStatus, $$$"""{"type":"error","error":{"type":"not_found_error","message":"model not found for {{{Key}}}"}}""");

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
