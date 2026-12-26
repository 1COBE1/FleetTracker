using FleetTracker.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace FleetTracker.API.Handlers;

/// <summary>
/// Turns domain exceptions into ProblemDetails responses. Anything else falls through
/// to the default handler and becomes a 500.
/// </summary>
public class ApiExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        int? statusCode = exception switch
        {
            EntityNotFoundException => StatusCodes.Status404NotFound,
            FleetRuleException or ConcurrencyException => StatusCodes.Status409Conflict,
            _ => null
        };

        if (statusCode is null) return false;

        httpContext.Response.StatusCode = statusCode.Value;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = { Status = statusCode, Detail = exception.Message }
        });
    }
}
