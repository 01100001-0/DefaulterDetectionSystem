using DefaulterDetectionSystem.UI.Components;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.HttpResults;

namespace DefaulterDetectionSystem.UI.Middleware;

/// <summary>Any 4xx/5xx answer without a body gets one: a page for browsers, problem JSON for other clients. The status code stays correct.</summary>
public static class ErrorResponses
{
    public static async Task WriteAsync(StatusCodeContext context)
    {
        var http = context.HttpContext;
        var code = http.Response.StatusCode;
        if (!http.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            await Results.Problem(title: Describe(code).Title, statusCode: code).ExecuteAsync(http);
            return;
        }
        // The page that failed already used this request's Blazor services and header; the error page gets fresh ones.
        http.Response.Headers.Remove("blazor-enhanced-nav");
        var original = http.RequestServices;
        await using var scope = original.CreateAsyncScope();
        http.RequestServices = scope.ServiceProvider;
        try { await new RazorComponentResult<ErrorPage>(new { Code = code }) { StatusCode = code }.ExecuteAsync(http); }
        finally { http.RequestServices = original; }
    }

    public static (string Title, string Text) Describe(int code) => code switch
    {
        400 => ("That request didn't work", "The form may have expired or something was not filled in correctly. Go back, refresh the page and try again."),
        403 => ("You don't have access", "Your account cannot do this. Sign in with a different account or ask your administrator."),
        404 => ("Page not found", "This page or record does not exist, or your account cannot open it."),
        405 => ("Page not found", "This address cannot be opened directly."),
        413 => ("That is too large", "Send smaller files or less text."),
        429 => ("Too many requests", "You have done this many times in a short while. Wait a minute and try again."),
        503 => ("We'll be right back", "The service is temporarily unavailable. Try again in a few minutes."),
        _ => ("Something went wrong", "The request could not be completed. Nothing else is needed from you; try again later.")
    };
}
