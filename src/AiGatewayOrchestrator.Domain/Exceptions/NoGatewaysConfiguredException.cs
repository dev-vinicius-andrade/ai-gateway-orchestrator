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

    private static string DescribeDisabled(int disabledCount) =>
        disabledCount == 1 ? "1 gateway is disabled" : $"{disabledCount} gateways are disabled";
}
