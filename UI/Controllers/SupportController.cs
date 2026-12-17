using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DefaulterDetectionSystem.UI.Controllers;

/// <summary>The one change a SupportAgent can make: send a replacement invitation link.</summary>
[Route("api/support")]
[Authorize(Roles = ProjectRoles.SupportAgent)]
[AutoValidateAntiforgeryToken]
public sealed class SupportController(InvitationResendService invitations, CurrentUser currentUser) : Controller
{
    [HttpPost("invitations/resend"), EnableRateLimiting("account")]
    public async Task<IActionResult> ResendInvitation([FromForm] Guid id, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty) return BadRequest();
        if (!invitations.CanSend) return LocalRedirect($"/support/invitations/{id}?result=email-configuration");
        var result = await invitations.ResendAsync(currentUser.Actor, id, cancellationToken);
        return LocalRedirect($"/support/invitations/{id}?result={result}");
    }
}
