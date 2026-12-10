namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// HttpClients for a gateway's later upstream sessions. Session generation 0 uses the relay's
/// shared typed client; every later generation of a gateway gets its own named client, so
/// <see cref="IHttpClientFactory"/> gives it its own handler and connection pool: a new session
/// never reuses a connection of an older one. Old handlers expire and are disposed by the factory
/// once no request uses them any more.
/// </summary>
internal sealed class UpstreamSessionClients(IHttpClientFactory factory)
{
    public const string ClientNamePrefix = "anthropic-messages-upstream";

    /// <summary>The client for <paramref name="generation"/> of the gateway; null for generation 0 (use the shared client).</summary>
    public HttpClient? For(Guid gatewayId, int generation)
    {
        if (generation <= 0)
            return null;

        var client = factory.CreateClient(ClientName(gatewayId, generation));
        // Like the shared client: the relay enforces first-event and idle timeouts itself.
        client.Timeout = Timeout.InfiniteTimeSpan;
        return client;
    }

    public static string ClientName(Guid gatewayId, int generation) => $"{ClientNamePrefix}:{gatewayId:N}:{generation}";
}
