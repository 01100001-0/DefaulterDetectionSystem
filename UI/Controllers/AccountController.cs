using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DefaulterDetectionSystem.UI.Controllers;

[Route("api/account")]
[EnableRateLimiting("account")]
[AutoValidateAntiforgeryToken]
public sealed class AccountController(SessionService sessions) : Controller
{
    [AllowAnonymous, HttpPost("login")]
    public async Task<IActionResult> Login([FromForm] LoginInput input, [FromForm] string? returnUrl,
        [FromServices] AccountService service, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return LoginFailed(returnUrl);
        var user = await service.LoginAsync(input, cancellationToken);
        if (user is null) return LoginFailed(returnUrl);

        await UserClaims.SignInAsync(HttpContext, sessions, user, input.RememberMe, cancellationToken);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : HomeFor(user.RoleName));
    }

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await UserClaims.SignOutAsync(HttpContext, sessions, cancellationToken);
        return LocalRedirect("/account/login");
    }

    [Authorize, HttpPost("password")]
    public async Task<IActionResult> ChangePassword([FromForm] ChangePasswordInput input, [FromServices] AccountService service,
        [FromServices] CurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return LocalRedirect("/account/password?result=invalid");
        ProjectUser? user;
        try { user = await service.ChangePasswordAsync(currentUser.Actor, input.CurrentPassword, input.NewPassword, input.ConfirmPassword, cancellationToken); }
        catch (ArgumentException) { return LocalRedirect("/account/password?result=invalid"); }
        if (user is null) return LocalRedirect("/account/password?result=wrong");
        // The change invalidated every existing session (including this one); sign this browser back in.
        await UserClaims.SignInAsync(HttpContext, sessions, user, rememberMe: false, cancellationToken);
        return LocalRedirect("/account/password?result=changed");
    }

    [AllowAnonymous, HttpPost("forgot-password")]
    public IActionResult ForgotPassword([FromForm] string? email, [FromServices] PasswordResetService resets, [FromServices] PasswordResetQueue queue)
    {
        if (!resets.CanSendEmail) return LocalRedirect("/account/forgot-password?result=unavailable");
        queue.Add(email);
        // Same answer, equally fast, whether or not the email has an account.
        return LocalRedirect("/account/forgot-password?result=sent");
    }

    [AllowAnonymous, HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromForm] ResetPasswordInput input, [FromServices] PasswordResetService resets, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return LocalRedirect($"/account/reset-password?error=invalid&token={Uri.EscapeDataString(input.Token ?? "")}");
        try
        {
            return await resets.CompleteAsync(input.Token, input.Password, input.ConfirmPassword, cancellationToken)
                ? LocalRedirect("/account/login?reset=true")
                : LocalRedirect("/account/reset-password?error=expired");
        }
        catch (ArgumentException) { return LocalRedirect($"/account/reset-password?error=invalid&token={Uri.EscapeDataString(input.Token ?? "")}"); }
    }

    [AllowAnonymous, HttpPost("complete-invitation")]
    public async Task<IActionResult> CompleteInvitation([FromForm] CompleteInvitationInput input,
        [FromServices] InvitationCompletionService service, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return InvitationFailed(input.Token, "invalid");
        try
        {
            var completed = await service.CompleteAsync(input.Token, input.DisplayName, input.Password, input.ConfirmPassword, cancellationToken);
            return completed ? LocalRedirect("/account/login?registered=true") : InvitationFailed(input.Token, "expired");
        }
        catch (ArgumentException)
        {
            return InvitationFailed(input.Token, "invalid");
        }
    }

    /// <summary>The first page each role lands on after signing in.</summary>
    public static string HomeFor(string role) => role switch
    {
        ProjectRoles.PlatformAdmin => "/admin",
        _ => "/dashboard"
    };

    private IActionResult LoginFailed(string? returnUrl) =>
        LocalRedirect("/account/login?error=invalid" + (Url.IsLocalUrl(returnUrl) ? "&returnUrl=" + Uri.EscapeDataString(returnUrl) : ""));

    private IActionResult InvitationFailed(string? token, string error) =>
        LocalRedirect($"/account/register?error={error}&token={Uri.EscapeDataString(token ?? "")}");
}
