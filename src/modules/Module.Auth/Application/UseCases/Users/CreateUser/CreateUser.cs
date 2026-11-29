using Common.Contracts.authentication;
using Common.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Users.CreateUser;

public class CreateUser(IAuthDbContext context, UserManager<AuthUser> userManager)
{
    public async Task<Result<CreateUserResponse>> Execute(ActorContext ctx, CreateUserRequest dto)
    {
        var normalizedEmail = dto.Email.Trim().ToUpperInvariant();

        var emailTaken = await context.AuthUsers
            .IgnoreQueryFilters()
            .AnyAsync(u => u.NormalizedEmail == normalizedEmail);
        if (emailTaken) return CreateUserErrors.EmailTaken;

        var role = await context.AuthRoles
            .FirstOrDefaultAsync(r => r.Id == dto.RoleId);
        if (role is null)
            return CreateUserErrors.RoleNotFound;

        // Anti-escalation: the actor can only grant a role whose permissions
        // they already hold (the owner passes because their role carries the
        // full claim set).
        var actorClaims = await PermissionGuard.GetActorClaimsAsync(context, ctx.UserId);
        var roleClaims = await PermissionGuard.GetRoleClaimsAsync(context, dto.RoleId);
        if (roleClaims.Any(c => !actorClaims.Contains(c)))
            return CreateUserErrors.RoleExceedsActorPermissions;

        var branchIds = dto.BranchIds.Distinct().ToList();
        if (branchIds.Count != 0)
        {
            var foundBranchIds = await context.Branches
                .Where(b => branchIds.Contains(b.Id))
                .Select(b => b.Id)
                .ToListAsync();

            if (foundBranchIds.Count != branchIds.Count)
                return CreateUserErrors.BranchesNotFound;
        }

        var newUser = new AuthUser
        {
            Id = Guid.NewGuid(),
            UserName = dto.Email.Trim(),
            Email = dto.Email.Trim(),
            EmailConfirmed = true,
            FirstName = dto.FirstName.Trim(),
            LastName = dto.LastName.Trim(),
            Status = UserStatus.PendingPasswordSetup,
            IsActive = true,
            LockoutEnabled = true,
            RoleId = dto.RoleId,
            CreatedBy = ctx.UserId,
            CreatedByName = ctx.FullName,
        };

        // UserManager normalizes, sets SecurityStamp/ConcurrencyStamp and
        // saves; manual creation leaves the stamps NULL and Identity blows up
        // the first time the user authenticates.
        var created = await userManager.CreateAsync(newUser);
        if (!created.Succeeded)
        {
            var duplicate = created.Errors.Any(e => e.Code == "DuplicateEmail" || e.Code == "DuplicateUserName");
            return duplicate
                ? CreateUserErrors.EmailTaken
                : new Error(ErrorCode.InternalError, "Failed to create user");
        }

        foreach (var branchId in branchIds)
        {
            context.UserBranches.Add(new UserBranch
            {
                UserId = newUser.Id,
                BranchId = branchId,
                CreatedBy = ctx.UserId,
                CreatedByName = ctx.FullName,
            });
        }

        await context.SaveChangesAsync();

        return new CreateUserResponse(newUser.Id);
    }
}
