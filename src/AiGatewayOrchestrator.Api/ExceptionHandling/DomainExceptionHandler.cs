using System.Diagnostics;
using AiGatewayOrchestrator.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.ExceptionHandling;

internal sealed class DomainExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainException domainException)
            return false;

        var problemDetails = MapToProblemDetails(domainException);
        httpContext.Response.StatusCode = problemDetails.Status!.Value;

        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }

    private static ProblemDetails MapToProblemDetails(DomainException exception)
    {
        var (status, title) = exception switch
        {
            GatewayNotFoundException => (StatusCodes.Status404NotFound, "Not Found"),
            InvalidPriorityException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidEffortLevelException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidGatewayConfigurationException => (StatusCodes.Status400BadRequest, "Bad Request"),
            NoGatewayProviderFoundException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidPromptException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidRoutingHistoryLimitException => (StatusCodes.Status400BadRequest, "Bad Request"),
            AllGatewaysFailedException => (StatusCodes.Status502BadGateway, "Bad Gateway"),
            GatewayProviderException => (StatusCodes.Status502BadGateway, "Bad Gateway"),
            NoGatewaysConfiguredException => (StatusCodes.Status503ServiceUnavailable, "Service Unavailable"),
            _ => (StatusCodes.Status500InternalServerError, "Internal Server Error"),
        };

        return new ProblemDetails
        {
            Status = status,
            Title = title,
            // Domain exception messages are secret-free by contract (provider failures
            // name the gateway kind and status only, never credentials or URLs).
            Detail = exception.Message,
        };
    }
}