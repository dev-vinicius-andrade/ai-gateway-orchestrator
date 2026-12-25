namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class InvalidUsagePeriodException(int days, int min, int max)
    : DomainException($"Usage days must be between {min} and {max}, got {days}.");
