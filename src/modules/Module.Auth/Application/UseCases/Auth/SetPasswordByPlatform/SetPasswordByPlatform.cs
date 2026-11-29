using Common.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Auth.SetPasswordByPlatform;

// Platform rescue (ApiKey, outside tenants): sets a password directly for any
// user — the day-one owner bootstrap and the permanent "owner locked out"
// mechanism. Tenant users keep the token flow (password-setup).
public class SetPasswordByPlatform(UserManager<AuthUser> userManager, IAuthDbContext context)
{
    public async Task<Result<SetPasswordResponse>> Execute(SetPasswordRequest dto)
    {
        var normalizedEmail = dto.Email.Trim().ToUpperInvariant();

        // Cross-tenant by design: the platform operates before any tenant
        // context exists.
        var user = await context.AuthUsers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail);

        if (user is null)
            return SetPasswordByPlatformErrors.UserNotFound;

        if (!user.IsActive)
            return SetPasswordByPlatformErrors.UserInactive;

        // Replace any existing password with the new one.
        if (!string.IsNullOrEmpty(user.PasswordHash))
        {
            await userManager.RemovePasswordAsync(user);
        }

        var result = await userManager.AddPasswordAsync(user, dto.NewPassword);
        if (!result.Succeeded)
        {
            return new Error(ErrorCode.ValidationError,
                "Contraseña inválida: " + string.Join(", ", result.Errors.Select(e => e.Description)));
        }

        // Rescue semantics: whatever locked the account out is cleared.
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        if (user.Status == UserStatus.PendingPasswordSetup)
            user.Status = UserStatus.Ready;

        await context.SaveChangesAsync();

        return new SetPasswordResponse(user.Id, user.Email!);
    }
}

public class SetPasswordRequest
{
    public string Email { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public record SetPasswordResponse(Guid UserId, string Email);

public static class SetPasswordByPlatformErrors
{
    public static readonly Error UserNotFound = new(ErrorCode.NotFound, "User not found");
    public static readonly Error UserInactive = new(ErrorCode.Forbidden, "User account is inactive");
}
