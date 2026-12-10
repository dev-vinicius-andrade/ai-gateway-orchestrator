namespace AiGatewayOrchestrator.Application.Models;

public enum SetupCodeVerdict
{
    /// <summary>The code matched.</summary>
    Accepted,

    /// <summary>The code did not match; the same code stays valid.</summary>
    Rejected,

    /// <summary>The code did not match and that was the last allowed attempt: a new code was issued and logged.</summary>
    RejectedAndReplaced,

    /// <summary>Setup already finished in this process; no code exists any more.</summary>
    SetupCompleted,
}
