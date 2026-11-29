using Common.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Auth.SetupPassword;

// First-login setup and admin-triggered reset share this endpoint: the token
// comes from GeneratePasswordResetToken (admin panel, users.password_reset).
public class SetupPassword(
    UserManager<AuthUser> userManager,
    IAuthDbContext context,
    ILogger<SetupPassword> logger)
{
    public async Task<Result<bool>> Execute(SetupPasswordRequest dto)
    {
        var normalizedEmail = dto.Email.Trim().ToUpperInvariant();

        var user = await context.AuthUsers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail);

        if (user is null || !user.IsActive)
            return SetupPasswordErrors.InvalidToken;

        var result = await userManager.ResetPasswordAsync(user, dto.Token.Trim(), dto.NewPassword);

        if (!result.Succeeded)
        {
            logger.LogWarning("Password setup failed for {Email}: {Errors}",
                normalizedEmail, string.Join(", ", result.Errors.Select(e => e.Description)));
            return SetupPasswordErrors.InvalidToken;
        }

        // A user who just proved account ownership (via the admin token) is
        // not left waiting out an ongoing lockout.
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;

        user.Status = UserStatus.Ready;
        await context.SaveChangesAsync();

        return true;
    }
}

public class SetupPasswordRequest
{
    public string Email { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public static class SetupPasswordErrors
{
    public static readonly Error InvalidToken = new(ErrorCode.ValidationError, "El enlace de configuración es inválido o ha expirado.");
}
