namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>First-run setup was attempted while an admin account already exists.</summary>
public sealed class SetupAlreadyCompleteException() : DomainException("Setup is already complete.");
