using Common.Contracts.authentication;
using Common.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Users;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Users.GeneratePasswordResetToken;

// Admin flow: generate a reset token for a user and hand it over out of band
// (panel message, chat, email when enabled). Gated by users.password_reset.
public class GeneratePasswordResetToken(UserManager<AuthUser> userManager, IAuthDbContext context)
{
    public async Task<Result<PasswordResetTokenResponse>> Execute(ActorContext ctx, Guid userId)
    {
        var user = await context.AuthUsers
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user is null)
            return GeneratePasswordResetTokenErrors.UserNotFound;

        // Anti-escalation: resetting a password is only allowed for users
        // whose role does not exceed the actor's permissions.
        var actorClaims = await PermissionGuard.GetActorClaimsAsync(context, ctx.UserId);
        var targetClaims = await PermissionGuard.GetRoleClaimsAsync(context, user.RoleId);
        if (targetClaims.Any(c => !actorClaims.Contains(c)))
            return GeneratePasswordResetTokenErrors.TargetExceedsActorPermissions;

        var token = await userManager.GeneratePasswordResetTokenAsync(user);

        return new PasswordResetTokenResponse(user.Email ?? string.Empty, token);
    }
}

public record PasswordResetTokenResponse(string Email, string Token);

public static class GeneratePasswordResetTokenErrors
{
    public static readonly Error UserNotFound = new(ErrorCode.NotFound, "User not found");
    public static readonly Error TargetExceedsActorPermissions = new(ErrorCode.Forbidden, "No puede restablecer la contraseña de un usuario con más permisos que usted");
}
