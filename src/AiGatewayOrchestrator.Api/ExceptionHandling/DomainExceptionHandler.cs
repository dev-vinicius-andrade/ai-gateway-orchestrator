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
            ApiKeyNotFoundException => (StatusCodes.Status404NotFound, "Not Found"),
            InvalidAdminAccountException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidSetupCodeException => (StatusCodes.Status400BadRequest, "Bad Request"),
            WrongCurrentPasswordException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidApiKeyNameException => (StatusCodes.Status400BadRequest, "Bad Request"),
            WrongUsernameOrPasswordException => (StatusCodes.Status401Unauthorized, "Unauthorized"),
            SetupAlreadyCompleteException => (StatusCodes.Status409Conflict, "Conflict"),
            SetupRequiredException => (StatusCodes.Status409Conflict, "Conflict"),
            InvalidPriorityException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidEffortLevelException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidGatewayConfigurationException => (StatusCodes.Status400BadRequest, "Bad Request"),
            NoGatewayProviderFoundException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidPromptException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidRoutingHistoryLimitException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidUsagePeriodException => (StatusCodes.Status400BadRequest, "Bad Request"),
            InvalidRelayEventQueryException => (StatusCodes.Status400BadRequest, "Bad Request"),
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