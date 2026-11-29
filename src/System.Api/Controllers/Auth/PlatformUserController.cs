using System.Api.Filters;
using System.Api.Result;
using Microsoft.AspNetCore.Mvc;
using Module.Auth.Application.UseCases.Auth.SetPasswordByPlatform;

namespace System.Api.Controllers.Auth;

// Platform-level operations (ApiKey, no tenant context, no session).
// Route follows the existing system controllers (Feature/Tenant).
[Route("api/system/User")]
[ApiController]
[Tags("Admin | System")]
[ApiKey]
public class PlatformUserController(SetPasswordByPlatform setPassword) : ControllerBase
{
    /// <summary>
    /// Platform rescue: sets a password directly for any user. Used for the
    /// cutover-day owner bootstrap and for locked-out owners; tenant users
    /// use the admin token flow instead (POST /api/User/{id}/password-reset).
    /// </summary>
    [HttpPost("set-password")]
    public async Task<IActionResult> SetPassword([FromBody] SetPasswordRequest request)
    {
        return await setPassword.Execute(request).ToValueOrProblemDetails();
    }
}
