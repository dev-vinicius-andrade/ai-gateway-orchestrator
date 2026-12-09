namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>Whether a routed prompt was served by some gateway or every attempt failed.</summary>
public enum RoutingOutcome
{
    Succeeded,
    Failed,
}
