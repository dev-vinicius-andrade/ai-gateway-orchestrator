namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>A password change was refused because the current password did not match.</summary>
public sealed class WrongCurrentPasswordException() : DomainException("The current password is wrong.");
