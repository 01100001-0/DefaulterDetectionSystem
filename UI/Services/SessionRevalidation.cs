using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Components.Server;

namespace DefaulterDetectionSystem.UI.Services;

/// <summary>An interactive page stays open without new requests, so it re-checks its session itself every few minutes.</summary>
public sealed class SessionRevalidation(ILoggerFactory loggers, IServiceScopeFactory scopes) : RevalidatingServerAuthenticationStateProvider(loggers)
{
    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(5);

    protected override async Task<bool> ValidateAuthenticationStateAsync(Microsoft.AspNetCore.Components.Authorization.AuthenticationState state, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await UserClaims.IsStillSignedInAsync(state.User, scope.ServiceProvider.GetRequiredService<SessionService>(), cancellationToken);
    }
}
