using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IUsageService
{
    /// <summary>Token totals per gateway and model over the last <paramref name="days"/> UTC days (1 to 90), today included.</summary>
    /// <exception cref="Domain.Exceptions.InvalidUsagePeriodException">The number of days is out of range.</exception>
    Task<UsageResponse> GetAsync(int days, CancellationToken cancellationToken = default);
}
