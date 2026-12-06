namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class AllGatewaysFailedException(IReadOnlyList<string> failures) : DomainException("All gateway providers failed.")
{
    public IReadOnlyList<string> Failures { get; } = failures;
}