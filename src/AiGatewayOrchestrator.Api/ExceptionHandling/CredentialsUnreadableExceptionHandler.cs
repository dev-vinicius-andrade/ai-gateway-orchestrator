using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.ExceptionHandling;

/// <summary>
/// Turns <see cref="GatewayCredentialsUnreadableException"/> into a 500 ProblemDetails that
/// names the gateway and the cause (key ring mismatch) without any stored value, and logs it
/// once at error level. The exception message itself is not echoed.
/// </summary>
internal sealed partial class CredentialsUnreadableExceptionHandler(
    ILogger<CredentialsUnreadableExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not GatewayCredentialsUnreadableException unreadable)
            return false;

        LogUnreadableCredentials(logger, unreadable.GatewayId, unreadable);
        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        await httpContext.Response.WriteAsJsonAsync(ToProblemDetails(unreadable.GatewayId), cancellationToken);
        return true;
    }

    private static ProblemDetails ToProblemDetails(Guid gatewayId) =>
        new()
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Internal Server Error",
            Detail = $"The stored credentials of gateway configuration '{gatewayId}' cannot be decrypted with the current Data Protection key ring.",
        };

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Stored credentials of gateway configuration {GatewayId} cannot be decrypted with the current Data Protection key ring")]
    private static partial void LogUnreadableCredentials(ILogger logger, Guid gatewayId, Exception exception);
}
