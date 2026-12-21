using System.Net;
using System.Net.Http.Json;
using AiGatewayOrchestrator.Api.Startup;
using AiGatewayOrchestrator.Application.DTOs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

public sealed class ForwardedHeadersTests
{
    private const string LoginRoute = "/api/auth/login";
    private const string ProxyAddress = "10.89.0.5";

    [Fact]
    public void ParseNetworks_ReadsCommaSeparatedCidrRanges()
    {
        var networks = TrustedProxyExtensions.ParseNetworks(" 10.0.0.0/8 , fd00::/8,,192.168.0.0/16 ");

        Assert.Equal(["10.0.0.0/8", "fd00::/8", "192.168.0.0/16"], networks.Select(network => network.ToString()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ParseNetworks_Unset_TrustsNothing(string? value) =>
        Assert.Empty(TrustedProxyExtensions.ParseNetworks(value));

    [Fact]
    public void ParseNetworks_InvalidEntry_FailsWithTheEntryName()
    {
        var error = Assert.Throws<InvalidOperationException>(() => TrustedProxyExtensions.ParseNetworks("10.0.0.0/8,not-a-range"));

        Assert.Contains("'not-a-range'", error.Message);
        Assert.Contains(TrustedProxyExtensions.KnownNetworksPath, error.Message);
    }

    [Fact]
    public async Task LoginRateLimit_BehindATrustedProxy_CountsEachClientSeparately()
    {
        using var factory = CreateFactoryBehindProxy("10.0.0.0/8");
        using var client = factory.CreateClient();

        await ExhaustLoginLimitAsync(client, "203.0.113.1");
        using var otherClient = await LoginAsync(client, "203.0.113.2");
        using var sameClient = await LoginAsync(client, "203.0.113.1");

        Assert.Equal(HttpStatusCode.Conflict, otherClient.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, sameClient.StatusCode);
    }

    [Fact]
    public async Task LoginRateLimit_ProxyNotTrusted_IgnoresTheForwardedAddress()
    {
        using var factory = CreateFactoryBehindProxy(knownNetworks: null);
        using var client = factory.CreateClient();

        await ExhaustLoginLimitAsync(client, "203.0.113.1");
        using var otherClient = await LoginAsync(client, "203.0.113.2");

        Assert.Equal(HttpStatusCode.TooManyRequests, otherClient.StatusCode);
    }

    [Fact]
    public async Task LoginRateLimit_ClientSpoofsAnEarlierHop_UsesTheAddressTheProxyAppended()
    {
        using var factory = CreateFactoryBehindProxy("10.0.0.0/8");
        using var client = factory.CreateClient();

        await ExhaustLoginLimitAsync(client, "203.0.113.1");
        using var spoofed = await LoginAsync(client, "198.51.100.7, 203.0.113.1");

        Assert.Equal(HttpStatusCode.TooManyRequests, spoofed.StatusCode);
    }

    private static async Task ExhaustLoginLimitAsync(HttpClient client, string forwardedFor)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var allowed = await LoginAsync(client, forwardedFor);
            Assert.Equal(HttpStatusCode.Conflict, allowed.StatusCode);
        }
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, LoginRoute)
        {
            Content = JsonContent.Create(new LoginRequest { Username = "admin", Password = "whatever password" }),
        };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return client.SendAsync(request);
    }

    // The test server has no connection address; a startup filter gives every request the
    // proxy's address, as nginx's connection to the API would have.
    private static WebApplicationFactory<Program> CreateFactoryBehindProxy(string? knownNetworks)
    {
        var settings = knownNetworks is null
            ? null
            : new Dictionary<string, string> { [TrustedProxyExtensions.KnownNetworksPath] = knownNetworks };
        return new GatewayApiFactory(settings: settings).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter>(new ProxyAddressStartupFilter(IPAddress.Parse(ProxyAddress)))));
    }

    private sealed class ProxyAddressStartupFilter(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = address;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
