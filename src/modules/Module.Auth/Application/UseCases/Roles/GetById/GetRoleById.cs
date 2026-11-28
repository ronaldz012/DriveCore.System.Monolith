using Common.Utilities;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Roles.Create;

namespace Module.Auth.Application.UseCases.Roles.GetById;

public class GetRoleById(IAuthDbContext dbContext)
{
    public async Task<Result<RoleDetailsDto>> Execute(Guid roleId)
    {
        var role = await dbContext.AuthRoles
            .Where(r => r.Id == roleId)
            .Select(r => new RoleDetailsDto
            {
                Id = r.Id,
                Name = r.Name ?? string.Empty,
            })
            .FirstOrDefaultAsync();

        if (role is null)
            return GetRoleByIdErrors.RoleNotFound;

        role.Permissions = await dbContext.RoleClaims
            .Where(rc => rc.RoleId == roleId && rc.ClaimType == AddRole.ClaimType)
            .Select(rc => rc.ClaimValue!)
            .OrderBy(p => p)
            .ToListAsync();

        return role;
    }
}
