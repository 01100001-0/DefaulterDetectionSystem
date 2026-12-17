using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DefaulterDetectionSystem.UI.Controllers;

/// <summary>Account help shared by the PlatformAdmin and SupportAgent.</summary>
[Route("api/accounts")]
[Authorize(Roles = $"{ProjectRoles.PlatformAdmin},{ProjectRoles.SupportAgent}")]
[AutoValidateAntiforgeryToken]
public sealed class AccountsController(AccountManagementService accounts, CurrentUser currentUser) : Controller
{
    [HttpPost("lock")]
    public Task<IActionResult> Lock([FromForm] Guid userId, [FromForm] string kind, CancellationToken cancellationToken) =>
        ChangeAsync(userId, kind, "locked", () => accounts.LockAsync(currentUser.Actor, userId, cancellationToken));

    [HttpPost("unlock")]
    public Task<IActionResult> Unlock([FromForm] Guid userId, [FromForm] string kind, CancellationToken cancellationToken) =>
        ChangeAsync(userId, kind, "unlocked", () => accounts.UnlockAsync(currentUser.Actor, userId, cancellationToken));

    private async Task<IActionResult> ChangeAsync(Guid userId, string kind, string success, Func<Task<bool>> change)
    {
        if (userId == Guid.Empty || kind is not ("users" or "staff")) return BadRequest();
        var area = currentUser.Actor.Role == ProjectRoles.PlatformAdmin ? "/admin" : "/support";
        return LocalRedirect($"{area}/{kind}/{userId}?result={(await change() ? success : "unchanged")}");
    }
}
