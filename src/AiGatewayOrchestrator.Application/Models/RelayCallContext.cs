namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// Who a relayed call belongs to: the client session key (see <see cref="SessionKeys"/>) and the
/// call's own id. Every event the call causes, gateway health changes included, carries both.
/// </summary>
public sealed record RelayCallContext(string SessionKey, Guid RequestId)
{
    /// <summary>A call that belongs to no client session (e.g. a Playground prompt).</summary>
    public static RelayCallContext Unattributed(Guid requestId) => new(SessionKeys.Unknown, requestId);
}

public static class SessionKeys
{
    /// <summary>The session key of calls whose client sent no session id.</summary>
    public const string Unknown = "unknown";
}
