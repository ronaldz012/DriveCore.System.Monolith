using Common.Contracts.authentication;
using Common.Contracts.authentication.dtos;
using Common.Utilities;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;

namespace Module.Auth.Application.UseCases.Users;

public class UserIntegrationService(IAuthDbContext context) : IUserIntegrationService
{
    public async Task<Result<List<UserDetailsDto>>> GetUsersByIds(List<Guid> userIds)
    {
        var usersFound = await context.AuthUsers
            .IgnoreQueryFilters()
            .Where(x => userIds.Contains(x.Id))
            .Select(u => new UserDetailsDto
            {
                Id = u.Id,
                Username = u.UserName!,
                Email = u.Email,
                FirstName = u.FirstName,
                LastName = u.LastName,
            })
            .ToListAsync();

        var missingUsersIds = userIds.Except(usersFound.Select(u => u.Id));
        if (missingUsersIds.Any()) return UserIntegrationServiceErrors.UsersNotFound;

        return usersFound;
    }
}
