using Common.Utilities;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Users.GetUserDetails;

public class GetUserDetails(IAuthDbContext context)
{
    public async Task<Result<GetUserDetailsResponse>> Execute(Guid id)
    {
        var result = await context.AuthUsers
            .IgnoreQueryFilters()
            .Where(u => u.Id == id)
            .Select(u => new GetUserDetailsResponse
            {
                Id = u.Id,
                UserName = u.UserName!,
                Email = u.Email!,
                FirstName = u.FirstName,
                LastName = u.LastName,
                RoleId = u.RoleId,
                RoleName = u.Role.Name ?? string.Empty,
                Status = u.Status,
                IsActive = u.IsActive,
                IsTenantOwner = u.IsTenantOwner,
                CreatedAt = u.CreatedAt,
                Branches = u.RoleId != Guid.Empty ? new List<UserBranchDetailDto>() : new List<UserBranchDetailDto>(),
            })
            .FirstOrDefaultAsync();

        if (result is null)
            return GetUserDetailsErrors.UserNotFound;

        result.Branches = await context.UserBranches
            .IgnoreQueryFilters()
            .Where(ub => ub.UserId == id && ub.DeletedAt == null)
            .Select(ub => new UserBranchDetailDto
            {
                BranchId = ub.BranchId,
                BranchName = ub.Branch.Name,
            })
            .ToListAsync();

        return result;
    }
}
