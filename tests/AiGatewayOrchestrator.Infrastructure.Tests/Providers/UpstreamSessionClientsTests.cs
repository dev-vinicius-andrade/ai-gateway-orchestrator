using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

/// <summary>A new upstream session generation goes over new connections (its own handler), never the old ones.</summary>
public sealed class UpstreamSessionClientsTests : IDisposable
{
    private readonly CountingHandler _shared = new();
    private readonly List<CountingHandler> _created = [];
    private readonly ServiceProvider _services;
    private readonly GatewayConfiguration _gateway = GatewayConfiguration.Create(
        "Primary", "anthropic-api-key", Priority.From(1), "claude-opus-5-5", EffortLevel.High, false,
        new Dictionary<string, string> { ["apiKey"] = "sk-test" });

    public UpstreamSessionClientsTests()
    {
        var services = new ServiceCollection();
        services.AddHttpClient();
        services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(builder =>
        {
            var handler = new CountingHandler();
            lock (_created)
                _created.Add(handler);
            builder.PrimaryHandler = handler;
        }));
        _services = services.BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    private AnthropicMessagesUpstream CreateSut() =>
        new(
            new HttpClient(_shared) { Timeout = Timeout.InfiniteTimeSpan },
            Options.Create(new AnthropicGatewayOptions()),
            new UpstreamSessionClients(_services.GetRequiredService<IHttpClientFactory>()));

    private async Task SendAsync(int generation, GatewayConfiguration? gateway = null)
    {
        var request = new UpstreamMessagesRequest(
            gateway ?? _gateway,
            AnthropicMessagesEndpoint.Messages,
            JsonNode.Parse("""{"model":"m","max_tokens":5,"messages":[{"role":"user","content":"hi"}]}""")!.AsObject(),
            AnthropicClientHeaders.None,
            Stream: false)
        {
            SessionGeneration = generation,
        };
        using var _ = await CreateSut().SendAsync(request);
    }

    [Fact]
    public async Task GenerationZero_UsesTheSharedClient()
    {
        await SendAsync(0);

        Assert.Equal(1, _shared.Requests);
        Assert.Empty(_created);
    }

    [Fact]
    public async Task LaterGeneration_UsesItsOwnConnections_SharedByItsRequests()
    {
        await SendAsync(1);
        await SendAsync(1);

        Assert.Equal(0, _shared.Requests);
        var handler = Assert.Single(_created);
        Assert.Equal(2, handler.Requests);
    }

    [Fact]
    public async Task EveryNewGeneration_GetsNewConnections()
    {
        await SendAsync(1);
        await SendAsync(2);

        Assert.Equal(2, _created.Count);
        Assert.All(_created, handler => Assert.Equal(1, handler.Requests));
    }

    [Fact]
    public async Task SameGenerationOfAnotherGateway_DoesNotShareConnections()
    {
        await SendAsync(1);
        await SendAsync(1, GatewayConfiguration.Create(
            "Backup", "anthropic-api-key", Priority.From(2), "m", EffortLevel.High, false, new Dictionary<string, string> { ["apiKey"] = "sk-2" }));

        Assert.Equal(2, _created.Count);
    }

    [Fact]
    public void ClientName_IsPerGatewayAndGeneration()
    {
        var gatewayId = Guid.NewGuid();

        Assert.NotEqual(UpstreamSessionClients.ClientName(gatewayId, 1), UpstreamSessionClients.ClientName(gatewayId, 2));
        Assert.StartsWith(UpstreamSessionClients.ClientNamePrefix, UpstreamSessionClients.ClientName(gatewayId, 1));
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        private int _requests;

        public int Requests => _requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"id":"msg_1"}""", Encoding.UTF8, "application/json"),
            });
        }
    }
}
