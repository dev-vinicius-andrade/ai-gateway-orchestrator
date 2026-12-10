namespace AiGatewayOrchestrator.Application.Models;

/// <summary>The <c>kind</c> values of session timeline events (a frontend contract).</summary>
public static class RelayEventKinds
{
    /// <summary>A <c>/v1/messages</c> call arrived (model asked for, prompt preview).</summary>
    public const string RequestStarted = "request-started";

    /// <summary>A gateway failed this call (gateway, reason).</summary>
    public const string AttemptFailed = "attempt-failed";

    /// <summary>The call moved to another gateway before any reply reached the client.</summary>
    public const string GatewaySwitched = "gateway-switched";

    /// <summary>A gateway continues a reply another gateway started and could not finish.</summary>
    public const string Takeover = "takeover";

    /// <summary>Every eligible gateway failed this round: the relay waits before the next one.</summary>
    public const string RetryWait = "retry-wait";

    /// <summary>The call ended with a reply (gateway, tokens, stop reason, duration).</summary>
    public const string RequestCompleted = "request-completed";

    /// <summary>The call ended without a reply (reason).</summary>
    public const string RequestFailed = "request-failed";

    public const string GatewayDown = "gateway-down";

    /// <summary>First success of a gateway after it was marked down.</summary>
    public const string GatewayUp = "gateway-up";

    /// <summary>A gateway was marked down too often and switched off.</summary>
    public const string GatewayParked = "gateway-parked";

    /// <summary>Repeated HTTP 502 answers: the gateway's next requests use a new upstream session.</summary>
    public const string NewSession = "new-session";
}
