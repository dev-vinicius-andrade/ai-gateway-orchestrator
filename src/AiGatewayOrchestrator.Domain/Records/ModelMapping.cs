namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>
/// A gateway's rule for client-requested models: a requested model that contains
/// <paramref name="Match"/> (ignoring case) is served with <paramref name="ModelId"/> first.
/// </summary>
public sealed record ModelMapping(string Match, string ModelId)
{
    public bool Matches(string requestedModel) =>
        requestedModel.Contains(Match, StringComparison.OrdinalIgnoreCase);
}
