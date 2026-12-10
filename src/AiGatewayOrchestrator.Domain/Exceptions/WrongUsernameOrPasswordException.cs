namespace AiGatewayOrchestrator.Domain.Exceptions;

/// <summary>A sign-in failed. The same message is used for an unknown username and a wrong password.</summary>
public sealed class WrongUsernameOrPasswordException() : DomainException("Wrong username or password.");
