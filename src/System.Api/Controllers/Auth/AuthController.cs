using System.Api.Result;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Auth.Login;
using Module.Auth.Application.UseCases.Auth.Logout;
using Module.Auth.Application.UseCases.Auth.SetupPassword;

namespace System.Api.Controllers.Auth
{
    [Route("api/[controller]")]
    [ApiController]
    [Tags("Authentication | Authorization")]
    public class AuthController(
        ISessionStateService sessionStateService,
        Login login,
        Logout logout,
        SetupPassword setupPassword,
        IAntiforgery antiforgery) : ControllerBase
    {
        [HttpGet("Me")]
        [Authorize]
        public IActionResult AuthMe()
        {
            return sessionStateService.GetSessionAsync().ToValueOrProblemDetails();
        }

        [HttpGet("health")]
        public IActionResult HealthCheck()
        {
            return Ok();
        }

        /// <summary>
        /// Bootstrap for the SPA: sets the XSRF-TOKEN cookie and returns the
        /// token value to echo in the X-XSRF-TOKEN header on unsafe methods.
        /// </summary>
        [HttpGet("antiforgery")]
        public IActionResult AntiforgeryToken()
        {
            var tokens = antiforgery.GetAndStoreTokens(HttpContext);
            return Ok(new { token = tokens.RequestToken });
        }

        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            return await login.Execute(request).ToValueOrProblemDetails();
        }

        [HttpPost("logout")]
        [Authorize]
        public async Task<IActionResult> LogoutUser()
        {
            await logout.Execute();
            return Ok();
        }

        /// <summary>
        /// Shared endpoint for first-login setup and admin-triggered resets:
        /// { email, token, newPassword }. The token comes from the admin
        /// panel (POST /api/User/{id}/password-reset).
        /// </summary>
        [HttpPost("password-setup")]
        [AllowAnonymous]
        public async Task<IActionResult> PasswordSetup([FromBody] SetupPasswordRequest request)
        {
            return await setupPassword.Execute(request).ToValueOrProblemDetails();
        }
    }
}
