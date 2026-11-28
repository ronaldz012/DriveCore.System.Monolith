using Common.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Roles.Create;

public class AddRole(IAuthDbContext dbContext)
{
    public const string ClaimType = "permission";

    public async Task<Result<Guid>> Execute(CreateRoleDto dto)
    {
        var trimmed = dto.Permissions
            .Select(p => p.Trim())
            .Where(p => p.Length != 0)
            .Distinct()
            .ToList();

        // Minimal shape check: a permission is "feature.action". There is no
        // catalog — the filter simply never grants a malformed string.
        if (trimmed.Any(p => !p.Contains('.')))
            return AddRoleErrors.InvalidPermissionFormat;

        var role = new AuthRole
        {
            Id = Guid.NewGuid(),
            Name = dto.Name.Trim(),
            NormalizedName = dto.Name.Trim().ToUpperInvariant(),
        };

        dbContext.AuthRoles.Add(role);

        foreach (var permission in trimmed)
        {
            dbContext.RoleClaims.Add(new IdentityRoleClaim<Guid>
            {
                RoleId = role.Id,
                ClaimType = ClaimType,
                ClaimValue = permission,
            });
        }

        await dbContext.SaveChangesAsync();

        return role.Id;
    }
}

public static class AddRoleErrors
{
    public static readonly Error InvalidPermissionFormat = new(
        ErrorCode.ValidationError,
        "Every permission must have the 'feature.action' format (e.g. 'products.read')");
}
