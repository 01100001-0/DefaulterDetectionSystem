using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DefaulterDetectionSystem.UI.Controllers;

[Route("api/business-applications")]
[Authorize(Roles = $"{ProjectRoles.BusinessVerifier},{ProjectRoles.PlatformAdmin}")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BusinessApplicationsController(ApplicationReviewService reviews, CurrentUser currentUser) : Controller
{
    [HttpPost("review"), Authorize(Roles = ProjectRoles.BusinessVerifier)]
    public async Task<IActionResult> Review([FromForm] Guid id, [FromForm] ReviewStatus decision, [FromForm] string? reason, CancellationToken cancellationToken)
    {
        try
        {
            var outcome = await reviews.ReviewAsync(currentUser.Actor, id, decision, reason, cancellationToken);
            return LocalRedirect(outcome == ReviewOutcome.Unchanged ? $"/review/applications/{id}?result=unchanged" : $"/review/applications?result={outcome.ToString().ToLowerInvariant()}");
        }
        catch (ArgumentException) { return LocalRedirect($"/review/applications/{id}?result=invalid"); }
    }

    [HttpGet("documents/{id:guid}")]
    public async Task<IActionResult> Document(Guid id, CancellationToken cancellationToken)
    {
        var file = await reviews.GetDocumentAsync(currentUser.Actor, id, cancellationToken);
        if (file is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Bytes, file.ContentType, file.FileName);
    }
}
