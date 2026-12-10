namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>A sign-in was attempted before first-run setup created the admin account.</summary>
public sealed class SetupRequiredException() : DomainException("Complete setup first.");
