using Common.Contracts.authentication;
using Common.Utilities;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Users.GetAllUsers;

public class GetAllUsers(IAuthDbContext context)
{
    public async Task<Result<GetUsersResponse>> Execute(ActorContext ctx, UserQueryDto request)
    {
        var query = context.AuthUsers.AsQueryable();

        if (!string.IsNullOrWhiteSpace(request.Filter))
        {
            var pattern = $"%{request.Filter.Trim()}%";
            query = query.Where(u =>
                EF.Functions.ILike(u.Email!, pattern) ||
                EF.Functions.ILike(u.FirstName, pattern) ||
                EF.Functions.ILike(u.LastName, pattern) ||
                EF.Functions.ILike(u.UserName!, pattern));
        }

        if (request.IsActive is not null)
            query = query.Where(u => u.IsActive == request.IsActive);

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(u => u.CreatedAt)
            .ApplyPagination(request)
            .Select(x => new GetUser
            {
                Id = x.Id,
                UserName = x.UserName!,
                FullName = x.FirstName + " " + x.LastName,
                Email = x.Email,
                FirstName = x.FirstName,
                LastName = x.LastName,
                RoleId = x.RoleId,
                RoleName = x.Role.Name ?? string.Empty,
                Status = x.Status,
                IsActive = x.IsActive,
                IsTenantOwner = x.IsTenantOwner,
            }).ToListAsync();

        var activeUsers = await context.AuthUsers
            .IgnoreQueryFilters()
            .CountAsync(u => u.TenantId == ctx.TenantId && u.IsActive);

        return new GetUsersResponse
        {
            Items = items,
            Page = request.Page,
            PageSize = request.PageSize,
            TotalCount = totalCount,
            ActiveUsers = activeUsers,
        };
    }
}
