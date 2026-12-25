using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class UsageEndpointTests
{
    private const string Route = "/api/usage";
    private const string Token = "oauth-usage-secret";

    private static readonly string[] Properties = ["days", "from", "to", "gateways"];
    private static readonly string[] GatewayProperties =
        ["gatewayId", "gatewayName", "requests", "inputTokens", "cacheReadTokens", "cacheWriteTokens", "outputTokens", "models"];
    private static readonly string[] ModelProperties =
        ["modelId", "requests", "inputTokens", "cacheReadTokens", "cacheWriteTokens", "outputTokens"];

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string route)
    {
        using var response = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string[] PropertyNames(JsonElement element) =>
        [.. element.EnumerateObject().Select(property => property.Name)];

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
            await Task.Delay(10, deadline.Token);
    }

    private static GatewayApiFactory CreateRelayFactory()
    {
        var handler = new FakeAnthropicHandler();
        handler.RespondTo(Token, () => FakeAnthropicHandler.Json(
            HttpStatusCode.OK,
            """{"id":"msg_1","type":"message","content":[],"usage":{"input_tokens":3,"cache_read_input_tokens":50,"cache_creation_input_tokens":2,"output_tokens":6}}"""));
        var factory = new GatewayApiFactory { UpstreamHandler = handler };
        factory.UseConfigurations(GatewayConfiguration.Create(
            "8token", "anthropic-subscription", Priority.From(1), "claude-opus-5-5", EffortLevel.High, false, new Dictionary<string, string> { ["oauthAccessToken"] = Token }));
        return factory;
    }

    private static StringContent Body() =>
        new("""{"model":"m","max_tokens":5,"messages":[{"role":"user","content":"hi"}]}""", Encoding.UTF8, "application/json");

    [Fact]
    public async Task Get_Empty_ReturnsTheLastSevenUtcDaysWithoutGateways()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var before = DateOnly.FromDateTime(DateTime.UtcNow);

        var usage = await GetJsonAsync(client, Route);

        Assert.Equal(Properties, PropertyNames(usage));
        Assert.Equal(7, usage.GetProperty("days").GetInt32());
        var to = DateOnly.ParseExact(usage.GetProperty("to").GetString()!, "yyyy-MM-dd");
        Assert.InRange(to, before, DateOnly.FromDateTime(DateTime.UtcNow));
        Assert.Equal(to.AddDays(-6), DateOnly.ParseExact(usage.GetProperty("from").GetString()!, "yyyy-MM-dd"));
        Assert.Equal(0, usage.GetProperty("gateways").GetArrayLength());
    }

    [Fact]
    public async Task Get_AfterRelayedCalls_ReturnsTheContractShape()
    {
        using var factory = CreateRelayFactory();
        using var client = factory.CreateAuthenticatedClient();
        for (var call = 0; call < 2; call++)
            using (var reply = await client.PostAsync("/v1/messages", Body()))
                Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        await WaitUntilAsync(() => factory.Usage.Count == 2);

        var usage = await GetJsonAsync(client, $"{Route}?days=2");

        var gateway = Assert.Single(usage.GetProperty("gateways").EnumerateArray());
        Assert.Equal(GatewayProperties, PropertyNames(gateway));
        Assert.Equal("8token", gateway.GetProperty("gatewayName").GetString());
        var model = Assert.Single(gateway.GetProperty("models").EnumerateArray());
        Assert.Equal(ModelProperties, PropertyNames(model));
        Assert.Equal("claude-opus-5-5", model.GetProperty("modelId").GetString());
        foreach (var totals in new[] { gateway, model })
            Assert.Equal(
                [2L, 6L, 100L, 4L, 12L],
                new[] { "requests", "inputTokens", "cacheReadTokens", "cacheWriteTokens", "outputTokens" }.Select(name => totals.GetProperty(name).GetInt64()));

        var entry = (await GetJsonAsync(client, "/api/routing-history"))[0];
        Assert.Equal((3, 50, 2, 6), (entry.GetProperty("inputTokens").GetInt32(), entry.GetProperty("cacheReadTokens").GetInt32(), entry.GetProperty("cacheWriteTokens").GetInt32(), entry.GetProperty("tokensUsed").GetInt32()));
    }

    [Fact]
    public async Task UsageStoreFailure_IsLoggedAndTheReplyAndHistoryAreUnaffected()
    {
        using var factory = CreateRelayFactory();
        factory.Usage.FailWrites = true;
        using var client = factory.CreateAuthenticatedClient();

        using var reply = await client.PostAsync("/v1/messages", Body());

        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        Assert.Contains("msg_1", await reply.Content.ReadAsStringAsync());
        Assert.Single(factory.History.Entries);
        await WaitUntilAsync(() => factory.Logs.Entries.Any(entry => entry.Message.StartsWith("Recording token usage of gateway 8token", StringComparison.Ordinal)));
        Assert.Equal(1, factory.Usage.FailedWrites);
    }

    [Fact]
    public async Task Playground_IsCountedToo()
    {
        using var factory = new GatewayApiFactory();
        factory.AddProvider("primary").RespondsWith(_ => new GatewayResponse("ok", "served", 5) { Usage = new TokenUsage(4, 3, null, 5) });
        factory.UseConfigurations(GatewayApiFactory.CreateConfiguration("primary", 1, "model-primary", new Dictionary<string, string>()));
        using var client = factory.CreateAuthenticatedClient();

        using var reply = await client.PostAsJsonAsync("/api/prompts", new { messages = new[] { new { role = "user", content = "hi" } } });
        await WaitUntilAsync(() => factory.Usage.Count == 1);

        var gateway = Assert.Single((await GetJsonAsync(client, Route)).GetProperty("gateways").EnumerateArray());
        Assert.Equal("model-primary", gateway.GetProperty("models")[0].GetProperty("modelId").GetString());
        Assert.Equal(4, gateway.GetProperty("inputTokens").GetInt64());
    }

    [Theory]
    [InlineData("?days=1", 1)]
    [InlineData("?days=90", 90)]
    [InlineData("?days=", 7)]
    public async Task Get_DaysInRange_AsksForThatPeriod(string query, int expected)
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        await GetJsonAsync(client, Route + query);

        Assert.Equal(expected, factory.Usage.LastPeriod!.Days);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("91")]
    [InlineData("abc")]
    [InlineData("1.5")]
    public async Task Get_InvalidDays_Returns400ProblemDetails(string days)
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync($"{Route}?days={days}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.Null(factory.Usage.LastPeriod);
    }

    [Fact]
    public async Task Get_WithoutApiKey_Returns401()
    {
        using var factory = new GatewayApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.Usage.LastPeriod);
    }
}
