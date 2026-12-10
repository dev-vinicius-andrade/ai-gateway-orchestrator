using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface ISetupApplicationService
{
    /// <summary>True until an admin exists; while true a setup code is guaranteed to have been logged.</summary>
    Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates the admin and the first API key ("Claude Code").</summary>
    /// <exception cref="Domain.Exceptions.SetupAlreadyCompleteException">An admin already exists.</exception>
    /// <exception cref="Domain.Exceptions.InvalidAdminAccountException">Username or password breaks the rules.</exception>
    /// <exception cref="Domain.Exceptions.InvalidSetupCodeException">The setup code does not match.</exception>
    Task<SetupResult> CompleteSetupAsync(SetupRequest request, CancellationToken cancellationToken = default);

    /// <summary>Startup: issues and logs a setup code when no admin exists.</summary>
    Task IssueSetupCodeIfRequiredAsync(CancellationToken cancellationToken = default);

    /// <summary>Startup recovery (<c>Auth:ResetAdmin</c>): deletes every admin; API keys and gateways stay.</summary>
    Task ResetAdminsAsync(CancellationToken cancellationToken = default);
}
