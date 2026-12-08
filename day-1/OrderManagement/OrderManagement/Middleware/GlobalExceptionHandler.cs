
using Microsoft.AspNetCore.Diagnostics;
using OrderManagement.Services;

namespace OrderManagement.Middleware;

public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OrderValidationException validationException)
        {
            httpContext.Response.StatusCode =
                StatusCodes.Status400BadRequest;

            await httpContext.Response.WriteAsJsonAsync(
                new
                {
                    success = false,
                    message = validationException.Message
                },
                cancellationToken);

            return true;
        }

        // Unexpected exceptions

        _logger.LogError(
            exception,
            "An unexpected error occurred while processing the request.");

        httpContext.Response.StatusCode =
            StatusCodes.Status500InternalServerError;

        await httpContext.Response.WriteAsJsonAsync(
            new
            {
                success = false,
                message = "An unexpected server error occurred."
            },
            cancellationToken);

        return true;
    }
}
