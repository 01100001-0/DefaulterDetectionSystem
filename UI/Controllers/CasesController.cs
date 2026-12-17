using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DefaulterDetectionSystem.UI.Controllers;

[Route("api/cases")]
[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CasesController(CaseService cases, CurrentUser currentUser) : Controller
{
    [HttpPost("review"), Authorize(Roles = ProjectRoles.CaseVerifier)]
    public async Task<IActionResult> Review([FromForm] Guid id, [FromForm] ReviewStatus decision, [FromForm] string? reason, [FromForm] long? version, CancellationToken cancellationToken)
    {
        try
        {
            var reviewed = await cases.ReviewAsync(currentUser.Actor, id, decision, reason, version, cancellationToken);
            return LocalRedirect(reviewed ? $"/review/cases?result={decision.ToString().ToLowerInvariant()}" : $"/cases/{id}?result=unchanged");
        }
        catch (ArgumentException) { return LocalRedirect($"/cases/{id}?result=invalid"); }
    }

    [HttpPost("settlement"), Authorize(Roles = $"{ProjectRoles.BusinessPrimeAdmin},{ProjectRoles.BusinessEmployee}")]
    public async Task<IActionResult> Settlement([FromForm] SettlementInput input, CancellationToken cancellationToken)
    {
        try { return LocalRedirect($"/cases/{input.CaseId}?result=" + (await cases.UpdateSettlementAsync(currentUser.Actor, input, cancellationToken) ? "settled" : "settlement-unchanged")); }
        catch (ArgumentException) { return LocalRedirect($"/cases/{input.CaseId}?result=settlement-invalid"); }
    }

    [HttpPost("details"), Authorize(Roles = $"{ProjectRoles.BusinessPrimeAdmin},{ProjectRoles.BusinessEmployee}")]
    public async Task<IActionResult> Details([FromForm] CaseDetailsInput input, CancellationToken cancellationToken)
    {
        try { return LocalRedirect($"/cases/{input.CaseId}?result=" + (await cases.UpdateDetailsAsync(currentUser.Actor, input, cancellationToken) ? "details-saved" : "details-unchanged")); }
        catch (ArgumentException ex) { return LocalRedirect($"/cases/{input.CaseId}?result=details-invalid&why={Uri.EscapeDataString(ex.Message.Split(" (Parameter")[0])}"); }
    }

    [HttpGet("evidence/{id:guid}")]
    public async Task<IActionResult> Evidence(Guid id, CancellationToken cancellationToken)
    {
        var file = await cases.GetEvidenceAsync(currentUser.Actor, id, cancellationToken);
        if (file is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Bytes, file.ContentType, file.FileName);
    }
}
