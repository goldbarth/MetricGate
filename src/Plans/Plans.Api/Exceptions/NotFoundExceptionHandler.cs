using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Plans.Domain.Exceptions;

namespace Plans.Api.Exceptions;

internal sealed class NotFoundExceptionHandler(IProblemDetailsService problemDetailsService)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken ct)
    {
        if (exception is not NotFoundException notFoundException)
            return false;

        httpContext.Response.StatusCode = StatusCodes.Status404NotFound;

        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Title  = "Resource not found",
                Detail = exception.Message,
                Extensions =
                {
                    ["resourceType"] = notFoundException.ResourceType,
                    ["resourceId"]   = notFoundException.ResourceId,
                },
            },
        });

        return true;
    }
}
