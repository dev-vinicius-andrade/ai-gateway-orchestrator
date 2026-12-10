using System.Globalization;

namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>No gateway can take a prompt: none is configured, or every configured one is inactive.</summary>
public sealed class NoGatewaysConfiguredException : DomainException
{
    public NoGatewaysConfiguredException()
        : base("No gateway configurations exist. Configure at least one gateway before sending prompts.")
    {
    }

    private NoGatewaysConfiguredException(string message)
        : base(message)
    {
    }

    /// <summary>Gateways exist but none is active (turned off, or its provider type is disabled in the server configuration).</summary>
    public static NoGatewaysConfiguredException AllDisabled(int disabledCount) =>
        new($"No active gateway: {DescribeDisabled(disabledCount)}.");

    /// <summary>Active gateways exist but every one is marked down by the circuit breaker.</summary>
    public static NoGatewaysConfiguredException AllDown(int downCount, DateTimeOffset nextBackAt) =>
        new($"No gateway available: {DescribeDown(downCount)} marked down after repeated failures; the next one is back at {nextBackAt.ToUniversalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture)} UTC.");

    private static string DescribeDown(int downCount) =>
        downCount == 1 ? "the only active gateway is" : $"all {downCount} active gateways are";

    private static string DescribeDisabled(int disabledCount) =>
        disabledCount == 1 ? "1 gateway is disabled" : $"{disabledCount} gateways are disabled";
}
