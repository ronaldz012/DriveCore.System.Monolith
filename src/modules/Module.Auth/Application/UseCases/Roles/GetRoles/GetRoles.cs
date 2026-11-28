using Common.Utilities;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;

namespace Module.Auth.Application.UseCases.Roles.GetRoles;

public class GetRoles(IAuthDbContext context)
{
    public async Task<Result<List<RoleListItemDto>>> Execute()
    {
        return await context.AuthRoles
            .OrderBy(x => x.Name)
            .Select(x => new RoleListItemDto
            {
                Id = x.Id,
                Name = x.Name ?? string.Empty,
            })
            .ToListAsync();
    }
}
