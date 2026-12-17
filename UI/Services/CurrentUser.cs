using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.UI.Services;

/// <summary>The signed-in user of a server-rendered request or controller action.
/// Interactive components read the cascading AuthenticationState instead (see <see cref="UserClaims.ToActor"/>).</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor)
{
    public Actor Actor => UserClaims.ToActor(accessor.HttpContext?.User) ?? throw new UnauthorizedAccessException("Sign in to continue.");
}
