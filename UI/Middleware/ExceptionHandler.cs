using Microsoft.AspNetCore.Diagnostics;
using Npgsql;
namespace DefaulterDetectionSystem.UI.Middleware;

/// <summary>Logs the full error for us and turns it into a plain status code; ErrorResponses writes what the visitor sees.</summary>
public sealed class ExceptionHandler(ILogger<ExceptionHandler> logger) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested) return ValueTask.FromResult(false);
        context.Response.StatusCode = exception switch
        {
            UnauthorizedAccessException => StatusCodes.Status403Forbidden,
            ArgumentException => StatusCodes.Status400BadRequest,
            BadHttpRequestException bad => bad.StatusCode,
            NpgsqlException and not PostgresException => StatusCodes.Status503ServiceUnavailable,   // database offline or unreachable
            _ => StatusCodes.Status500InternalServerError
        };
        if (context.Response.StatusCode < 500) logger.LogWarning("Refused ({Status}): {Method} {Path}", context.Response.StatusCode, context.Request.Method, context.Request.Path);
        else logger.LogError(exception, "Request failed: {Method} {Path}", context.Request.Method, context.Request.Path);
        return ValueTask.FromResult(true);
    }
}
