using Common.Contracts.authentication;
using Common.Utilities;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Users.UpdateUserStatus;

public class UpdateUserStatus(IAuthDbContext context, ISessionStateService sessionState)
{
    public async Task<Result<bool>> Execute(ActorContext ctx, Guid id)
    {
        var user = await context.AuthUsers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return UpdateUserStatusErrors.UserNotFound;

        user.IsActive = !user.IsActive;

        await context.SaveChangesAsync();

        sessionState.InvalidateUser(id);

        return true;
    }
}
