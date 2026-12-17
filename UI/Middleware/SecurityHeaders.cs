namespace DefaulterDetectionSystem.UI.Middleware;

/// <summary>Headers every response carries, error pages included.</summary>
public static class SecurityHeaders
{
    /// <summary>The only pages search engines should list. Everything else is private or useless in search results.</summary>
    public static readonly string[] PublicPages = ["/lookup", "/business/apply", "/account/login"];

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, bool development)
    {
        // Visual Studio's live-reload opens its own local connection; production allows only this site.
        var connect = development ? "'self' ws: wss: http://localhost:* https://localhost:*" : "'self'";
        var policy = string.Join("; ",
            "default-src 'self'", "script-src 'self'",                                   // no inline scripts and no scripts from other sites
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com", "font-src 'self' https://fonts.gstatic.com",
            "img-src 'self' data:", $"connect-src {connect}", "object-src 'none'", "base-uri 'self'", "form-action 'self'", "frame-ancestors 'none'");
        return app.Use((context, next) =>
        {
            // OnStarting, because the error handler clears headers that were set earlier.
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                var path = context.Request.Path.Value ?? "/";
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "same-origin";                                // invitation tokens in URLs never leave the site
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                headers["Cross-Origin-Resource-Policy"] = "same-origin";
                headers.ContentSecurityPolicy = policy;
                // Pages show personal data, so only static files may be cached.
                if (!Path.HasExtension(path)) headers.CacheControl = "no-store";
                if (!Path.HasExtension(path) && !PublicPages.Contains(path, StringComparer.OrdinalIgnoreCase)) headers["X-Robots-Tag"] = "noindex, nofollow";
                return Task.CompletedTask;
            });
            return next(context);
        });
    }
}
