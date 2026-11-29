using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;

namespace Module.Auth.Application.UseCases.Users;

// Anti-escalation guard: an actor may only grant permissions they hold.
// Shared by CreateUser and UpdateUser when assigning roles.
public static class PermissionGuard
{
    public const string ClaimType = "permission";

    public static async Task<HashSet<string>> GetActorClaimsAsync(IAuthDbContext context, Guid userId)
    {
        var roleId = await context.AuthUsers
            .IgnoreQueryFilters()
            .Where(u => u.Id == userId)
            .Select(u => u.RoleId)
            .FirstOrDefaultAsync();

        if (roleId == Guid.Empty)
            return [];

        return await GetRoleClaimsAsync(context, roleId);
    }

    public static async Task<HashSet<string>> GetRoleClaimsAsync(IAuthDbContext context, Guid roleId)
    {
        var claims = await context.RoleClaims
            .IgnoreQueryFilters()
            .Where(rc => rc.RoleId == roleId && rc.ClaimType == ClaimType)
            .Select(rc => rc.ClaimValue!)
            .ToListAsync();

        return claims.ToHashSet();
    }
}
