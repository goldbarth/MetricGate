using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Plans.Domain.Exceptions;

namespace Plans.Api.Exceptions;

internal sealed class DomainExceptionHandler(IProblemDetailsService problemDetailsService)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken ct)
    {
        if (exception is not DomainException domainException)
            return false;

        var statusCode = domainException.Code switch
        {
            "tenant.has_descendants" => StatusCodes.Status409Conflict,
            _                        => StatusCodes.Status422UnprocessableEntity,
        };

        httpContext.Response.StatusCode = statusCode;

        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Title  = "Domain rule violation",
                Detail = exception.Message,
                Extensions = { ["code"] = domainException.Code },
            },
        });

        return true;
    }
}
