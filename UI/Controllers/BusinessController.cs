using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using DefaulterDetectionSystem.UI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DefaulterDetectionSystem.UI.Controllers;

[Route("api/business")]
[Authorize(Roles = ProjectRoles.BusinessPrimeAdmin)]
[AutoValidateAntiforgeryToken]
public sealed class BusinessController(BusinessProfileService profiles, CurrentUser currentUser) : Controller
{
    [HttpPost("profile")]
    public async Task<IActionResult> UpdateProfile([FromForm] BusinessProfileInput input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return LocalRedirect("/business/profile?result=invalid");
        input.Phone = PhoneRules.Combine(input.PhoneCountry, input.Phone);
        try { return LocalRedirect(await profiles.UpdateAsync(currentUser.Actor, input, cancellationToken) ? "/business/profile?result=saved" : "/business/profile?result=unchanged"); }
        catch (ArgumentException) { return LocalRedirect("/business/profile?result=invalid"); }
    }
}
