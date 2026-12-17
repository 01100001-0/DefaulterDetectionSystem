using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
namespace DefaulterDetectionSystem.UI.Controllers;

[Authorize(Roles = ProjectRoles.PlatformAdmin)]
[Route("api/admin")]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminController(StaffAccountService staff, AccountManagementService accounts, AdminRecordsService records,
    CurrentUser session, InvitationResendService invitations, ILogger<AdminController> logger) : Controller
{
    [HttpPost("staff"), EnableRateLimiting("account")]
    public async Task<IActionResult> CreateStaff([FromForm] StaffAccountInput input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return LocalRedirect("/admin/staff?result=invalid");
        try
        {
            var id = await staff.CreateAsync(session.Actor, input, cancellationToken);
            return LocalRedirect(id == Guid.Empty ? "/admin/staff?result=duplicate" : $"/admin/staff/{id}?result=created");
        }
        catch (ArgumentException) { return LocalRedirect("/admin/staff?result=invalid"); }
        catch (Exception exception) when (exception is not OperationCanceledException and not UnauthorizedAccessException)
        { logger.LogError(exception, "Staff creation could not be confirmed"); return LocalRedirect("/admin/staff?result=unavailable"); }
    }

    [HttpPost("accounts/status")]
    public async Task<IActionResult> SetAccountStatus([FromForm] Guid userId, [FromForm] bool? isActive, [FromForm] string kind, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || userId == Guid.Empty || isActive is null || kind is not ("users" or "staff")) return BadRequest();
        var result = "unavailable";
        try { result = await accounts.SetActiveAsync(session.Actor, userId, isActive.Value, cancellationToken) ? "updated" : "unchanged"; }
        catch (Exception exception) when (exception is not OperationCanceledException and not UnauthorizedAccessException)
        { logger.LogError(exception, "Account access change could not be confirmed"); }
        return LocalRedirect($"/admin/{kind}/{userId}?result={result}");
    }

    [HttpPost("staff/password"), EnableRateLimiting("account")]
    public async Task<IActionResult> ResetStaffPassword([FromForm] Guid userId, [FromForm] string kind, [FromForm] string? password,
        [FromForm] string? confirmPassword, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || kind is not ("users" or "staff")) return BadRequest();
        string result;
        try { result = await staff.ResetPasswordAsync(session.Actor, userId, password ?? "", confirmPassword ?? "", cancellationToken) ? "password" : "unchanged"; }
        catch (ArgumentException) { result = "password-invalid"; }
        return LocalRedirect($"/admin/{kind}/{userId}?result={result}");
    }

    [HttpPost("businesses/status")]
    public async Task<IActionResult> SetBusinessStatus([FromForm] Guid id, [FromForm] bool? isActive, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty || isActive is null) return BadRequest();
        var result = await accounts.SetBusinessActiveAsync(session.Actor, id, isActive.Value, cancellationToken) ? "updated" : "unchanged";
        return LocalRedirect($"/admin/businesses/{id}?result={result}");
    }

    [HttpPost("invitations/revoke")]
    public async Task<IActionResult> RevokeInvitation([FromForm] Guid id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || id == Guid.Empty) return BadRequest();
        var result = "unavailable";
        try { result = await records.RevokeInvitationAsync(session.Actor, id, cancellationToken) ? "revoked" : "unchanged"; }
        catch (Exception exception) when (exception is not OperationCanceledException and not UnauthorizedAccessException)
        { logger.LogError(exception, "Invitation revocation could not be confirmed"); }
        return LocalRedirect($"/admin/invitations/{id}?result={result}");
    }

    [HttpGet("evidence/{id:guid}")]
    public async Task<IActionResult> DownloadEvidence(Guid id, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty) return BadRequest();
        var evidence = await records.GetEvidenceAsync(session.Actor, id, cancellationToken);
        if (evidence is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(evidence.Bytes, "application/octet-stream", Path.GetFileName(evidence.FileName));
    }

    [HttpPost("invitations/resend"), EnableRateLimiting("account")]
    public async Task<IActionResult> ResendInvitation([FromForm] Guid id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || id == Guid.Empty) return BadRequest();
        if (!invitations.CanSend)
            return LocalRedirect($"/admin/invitations/{id}?result=email-configuration");
        var result = "unavailable";
        try { result = await invitations.ResendAsync(session.Actor, id, cancellationToken); }
        catch (Exception exception) when (exception is not OperationCanceledException and not UnauthorizedAccessException)
        { logger.LogError(exception, "Invitation resend could not be confirmed"); }
        return LocalRedirect($"/admin/invitations/{id}?result={result}");
    }
}
