using IPNetwork = System.Net.IPNetwork;
using Microsoft.AspNetCore.HttpOverrides;

namespace AiGatewayOrchestrator.Api.Startup;

/// <summary>
/// Trusts <c>X-Forwarded-For</c> / <c>X-Forwarded-Proto</c> from the reverse proxies listed in
/// <c>ForwardedHeaders:KnownNetworks</c> (comma-separated CIDR ranges, e.g. the container network
/// nginx runs in), so the login rate limit and logs see each client's own address instead of the
/// proxy's. Only the last hop is read (<c>ForwardLimit = 1</c>): nginx appends the address it saw,
/// so a client cannot pick its own address by sending the header. Unset means nothing is trusted.
/// </summary>
internal static class TrustedProxyExtensions
{
    public const string KnownNetworksPath = "ForwardedHeaders:KnownNetworks";

    public static WebApplicationBuilder AddTrustedForwardedHeaders(this WebApplicationBuilder builder)
    {
        var networks = ParseNetworks(builder.Configuration[KnownNetworksPath]);
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            // With both trust lists empty the middleware would trust every sender, so no
            // configured network means the headers are not read at all.
            options.ForwardedHeaders = networks.Count == 0
                ? ForwardedHeaders.None
                : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var network in networks)
                options.KnownIPNetworks.Add(network);
        });
        return builder;
    }

    /// <summary>Parses the comma-separated CIDR list; an invalid entry stops startup with a clear message.</summary>
    public static IReadOnlyList<IPNetwork> ParseNetworks(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return [];

        return value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ParseNetwork)
            .ToList();
    }

    private static IPNetwork ParseNetwork(string entry) =>
        IPNetwork.TryParse(entry, out var network)
            ? network
            : throw new InvalidOperationException(
                $"{KnownNetworksPath} entry '{entry}' is not a CIDR range such as 10.0.0.0/8 or fd00::/8.");
}
