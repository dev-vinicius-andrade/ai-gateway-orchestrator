using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// The one-time first-run setup code, kept in memory only (register as a singleton). Each issued
/// code is written to the log at Warning level; after setup no code is ever issued or logged again
/// by this process.
/// </summary>
public interface ISetupCodeService
{
    /// <summary>Replaces any current code with a new one and logs it.</summary>
    void Issue();

    /// <summary>Issues a code unless one is current or setup already finished.</summary>
    void EnsureIssued();

    /// <summary>
    /// Compares <paramref name="candidate"/> with the current code, ignoring case, spaces and dashes,
    /// in constant time. The fifth consecutive miss replaces the code.
    /// </summary>
    SetupCodeVerdict Verify(string? candidate);

    /// <summary>Clears the code for good once the admin exists.</summary>
    void Complete();
}
