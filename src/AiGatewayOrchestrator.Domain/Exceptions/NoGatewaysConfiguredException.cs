namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class NoGatewaysConfiguredException()
    : DomainException("No gateway configurations exist. Configure at least one gateway before sending prompts.");
