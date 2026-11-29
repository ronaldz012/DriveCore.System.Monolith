using Common.Contracts.authentication;
using Common.Utilities;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Users.UpdateUser;

public class UpdateUser(IAuthDbContext context, ISessionStateService sessionState)
{
    public async Task<Result<UpdateUserResponse>> Execute(ActorContext ctx, Guid id, UpdateUserRequest dto)
    {
        var user = await context.AuthUsers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user is null)
            return UpdateUserErrors.UserNotFound;

        if (dto.RoleId is not null && dto.RoleId != user.RoleId)
        {
            if (user.IsTenantOwner)
                return UpdateUserErrors.CannotChangeTenantOwnerRole;

            var role = await context.AuthRoles
                .FirstOrDefaultAsync(r => r.Id == dto.RoleId);
            if (role is null)
                return UpdateUserErrors.RoleNotFound;

            // Anti-escalation: only grantable when the actor already holds
            // every permission of the target role.
            var actorClaims = await PermissionGuard.GetActorClaimsAsync(context, ctx.UserId);
            var roleClaims = await PermissionGuard.GetRoleClaimsAsync(context, role.Id);
            if (roleClaims.Any(c => !actorClaims.Contains(c)))
                return UpdateUserErrors.RoleExceedsActorPermissions;

            user.RoleId = role.Id;
        }

        if (dto.BranchIds is not null)
        {
            var branchIds = dto.BranchIds.Distinct().ToList();

            if (branchIds.Count != 0)
            {
                var foundBranchIds = await context.Branches
                    .Where(b => branchIds.Contains(b.Id))
                    .Select(b => b.Id)
                    .ToListAsync();

                if (foundBranchIds.Count != branchIds.Count)
                    return UpdateUserErrors.BranchesNotFound;
            }

            var existing = await context.UserBranches
                .IgnoreQueryFilters()
                .Where(ub => ub.UserId == id)
                .ToListAsync();

            var toRemove = existing
                .Where(e => !branchIds.Contains(e.BranchId))
                .ToList();

            var toAdd = branchIds
                .Where(bid => existing.All(e => e.BranchId != bid))
                .Select(bid => new UserBranch
                {
                    UserId = id,
                    BranchId = bid,
                    CreatedBy = ctx.UserId,
                    CreatedByName = ctx.FullName,
                })
                .ToList();

            foreach (var item in toRemove)
                context.UserBranches.Remove(item);

            foreach (var item in toAdd)
                context.UserBranches.Add(item);
        }

        if (dto.FirstName is not null) user.FirstName = dto.FirstName.Trim();
        if (dto.LastName is not null) user.LastName = dto.LastName.Trim();

        await context.SaveChangesAsync();

        // Permission/branch changes must not ride the 30-minute cache.
        sessionState.InvalidateUser(id);

        return new UpdateUserResponse(user.Id);
    }
}
