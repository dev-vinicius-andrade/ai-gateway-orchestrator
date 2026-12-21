using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>
/// One gateway configuration tried while routing a prompt. Gateway name and provider type
/// are snapshots taken at routing time, so the attempt stays readable after the gateway is
/// renamed or deleted. <paramref name="ModelId"/> is the model the attempt asked the gateway
/// for (a gateway may be tried with its primary model, then its fallbacks); null when no model
/// was sent (no provider handles the gateway, or an entry stored before models were recorded).
/// Never carries prompt / response content or credentials.
/// </summary>
public sealed record RoutingAttempt(
    int Order,
    Guid GatewayId,
    string GatewayName,
    string ProviderType,
    bool Succeeded,
    string? FailureMessage,
    string? ModelId = null)
{
    public const int MaxFailureMessageLength = 500;

    public static RoutingAttempt Success(int order, GatewayConfiguration configuration, string? modelId = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new RoutingAttempt(order, configuration.Id, configuration.Name, configuration.ProviderType, Succeeded: true, FailureMessage: null, modelId);
    }

    /// <summary>A failed attempt; <paramref name="failureMessage"/> is cut to <see cref="MaxFailureMessageLength"/> characters.</summary>
    public static RoutingAttempt Failure(int order, GatewayConfiguration configuration, string failureMessage, string? modelId = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(failureMessage);
        return new RoutingAttempt(order, configuration.Id, configuration.Name, configuration.ProviderType, Succeeded: false, Truncate(failureMessage), modelId);
    }

    private static string Truncate(string message) =>
        message.Length <= MaxFailureMessageLength ? message : message[..MaxFailureMessageLength];
}
