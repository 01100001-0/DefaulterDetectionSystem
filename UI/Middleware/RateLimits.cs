using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace DefaulterDetectionSystem.UI.Middleware;

/// <summary>Requests allowed per visitor (IP address) per minute. Above that the answer is 429 "Too many requests".</summary>
public static class RateLimits
{
    private const int AccountForms = 10;    // sign-in, passwords, invitations
    private const int PublicSearches = 15;  // /lookup without an account
    private const int OpenConnections = 30; // interactive pages (application and case forms)

    public static IServiceCollection AddRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var everything = configuration.GetValue("RateLimits:RequestsPerMinute", 300);
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) => { context.HttpContext.Response.Headers.RetryAfter = "60"; return ValueTask.CompletedTask; };
            options.AddPolicy("account", context => PerMinute("account", context, AccountForms));
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                Path.HasExtension(context.Request.Path.Value) ? RateLimitPartition.GetNoLimiter("files")
                : HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments("/lookup") ? PerMinute("lookup", context, PublicSearches)
                : context.Request.Path.StartsWithSegments("/_blazor/negotiate") ? PerMinute("connect", context, OpenConnections)
                : PerMinute("all", context, everything));
        });
    }

    private static RateLimitPartition<string> PerMinute(string name, HttpContext context, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter($"{name}:{context.Connection.RemoteIpAddress}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
}
