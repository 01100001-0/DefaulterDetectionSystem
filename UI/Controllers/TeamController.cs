using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DefaulterDetectionSystem.UI.Controllers;

[Route("api/team")]
[Authorize(Roles = ProjectRoles.BusinessPrimeAdmin)]
[AutoValidateAntiforgeryToken]
public sealed class TeamController(TeamService team, CurrentUser currentUser) : Controller
{
    [HttpPost("invitations"), EnableRateLimiting("account")]
    public async Task<IActionResult> Invite([FromForm] EmployeeInvitationInput input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return Back("invalid");
        try { return Back((await team.InviteAsync(currentUser.Actor, input, cancellationToken)).ToString().ToLowerInvariant()); }
        catch (ArgumentException) { return Back("invalid"); }
    }

    [HttpPost("invitations/revoke")]
    public async Task<IActionResult> Revoke([FromForm] Guid id, CancellationToken cancellationToken) =>
        Back(await team.RevokeAsync(currentUser.Actor, id, cancellationToken) ? "revoked" : "unchanged");

    [HttpPost("members/status")]
    public async Task<IActionResult> SetStatus([FromForm] Guid userId, [FromForm] bool isActive, CancellationToken cancellationToken)
    {
        try { return Back(await team.SetEmployeeActiveAsync(currentUser.Actor, userId, isActive, cancellationToken) ? "updated" : "unchanged"); }
        catch (ArgumentException) { return Back("invalid"); }
    }

    private IActionResult Back(string result) => LocalRedirect($"/team?result={result}");
}
