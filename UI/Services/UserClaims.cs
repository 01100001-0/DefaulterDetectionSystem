using System.Globalization;
using System.Security.Claims;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace DefaulterDetectionSystem.UI.Services;

/// <summary>The single place that knows how a signed-in user is stored in the auth cookie.</summary>
public static class UserClaims
{
    private const string BusinessId = "business_id";
    private const string AccountVersion = "account_version";
    private const string SessionId = "session_id";

    /// <summary>Starts a server-side session and issues the cookie that points to it.</summary>
    public static async Task SignInAsync(HttpContext context, SessionService sessions, ProjectUser user, bool rememberMe, CancellationToken cancellationToken)
    {
        // A new session id on every sign-in; an older one from this browser stops working.
        await EndSessionAsync(context, sessions, cancellationToken);
        var sessionId = await sessions.StartAsync(user.Id, context.Request.Headers.UserAgent, cancellationToken);
        var properties = new AuthenticationProperties { IsPersistent = rememberMe };
        // Without "Remember me" the cookie ends after 1 hour without activity; the session never outlives 8 hours either way.
        if (rememberMe) properties.ExpiresUtc = DateTimeOffset.UtcNow + SessionService.MaximumLifetime;
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, Create(user, sessionId), properties);
    }

    public static async Task SignOutAsync(HttpContext context, SessionService sessions, CancellationToken cancellationToken)
    {
        await EndSessionAsync(context, sessions, cancellationToken);
        await context.SignOutAsync();
    }

    private static ClaimsPrincipal Create(ProjectUser user, Guid sessionId)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, user.Id.ToString()), new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Email, user.Email), new(ClaimTypes.Role, user.RoleName),
            new(AccountVersion, Version(user)), new(SessionId, sessionId.ToString())
        ];
        if (user.BusinessId is not null) claims.Add(new(BusinessId, user.BusinessId.Value.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static Actor? ToActor(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
            return null;
        Guid? businessId = Guid.TryParse(principal.FindFirstValue(BusinessId), out var value) ? value : null;
        return new Actor(id, businessId, principal.FindFirstValue(ClaimTypes.Role) ?? "");
    }

    /// <summary>Cookie check on every request: the session must be open, in the same browser, and the account unchanged.</summary>
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var http = context.HttpContext;
        var sessions = http.RequestServices.GetRequiredService<SessionService>();
        if (Ids(context.Principal) is { } ids && IsCurrent(context.Principal!,
                await sessions.FindAccountAsync(ids.Session, ids.User, http.Request.Headers.UserAgent, http.RequestAborted))) return;
        context.RejectPrincipal();
        await http.SignOutAsync();
    }

    /// <summary>The same check for an open Blazor page.</summary>
    public static async Task<bool> IsStillSignedInAsync(ClaimsPrincipal principal, SessionService sessions, CancellationToken cancellationToken) =>
        Ids(principal) is { } ids && IsCurrent(principal, await sessions.FindAccountAsync(ids.Session, ids.User, cancellationToken));

    private static bool IsCurrent(ClaimsPrincipal principal, ProjectUser? user) =>
        user is not null && user.IsActive && ToActor(principal) is { } actor && user.RoleName == actor.Role && user.BusinessId == actor.BusinessId &&
        Version(user) == principal.FindFirstValue(AccountVersion);

    private static (Guid Session, Guid User)? Ids(ClaimsPrincipal? principal) =>
        ToActor(principal) is { } actor && Guid.TryParse(principal!.FindFirstValue(SessionId), out var session) ? (session, actor.UserId) : null;

    private static async Task EndSessionAsync(HttpContext context, SessionService sessions, CancellationToken cancellationToken)
    {
        if (Ids(context.User) is { } ids) await sessions.EndAsync(ids.Session, cancellationToken);
    }

    private static string Version(ProjectUser user) => user.UpdatedDate.Ticks.ToString(CultureInfo.InvariantCulture);
}
