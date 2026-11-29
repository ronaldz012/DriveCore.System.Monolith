using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Module.Auth.Domain.Entities;
using Module.Auth.Infrastructure.Persistence;

namespace Test.Auth;

// Minimal real UserManager over the InMemory AuthDbContext: CreateAsync
// normalizes, hashes and sets security stamps exactly like production.
// Password policy mirrors the production setup (RequiredLength = 8 plus the
// Identity defaults: upper, lower, digit and symbol).
public static class TestUserManager
{
    public static UserManager<AuthUser> Create(AuthDbContext db)
    {
        var store = new UserStore<AuthUser, AuthRole, AuthDbContext, Guid>(db);
        return new UserManager<AuthUser>(
            store,
            Options.Create(new IdentityOptions { Password = { RequiredLength = 8 } }),
            new PasswordHasher<AuthUser>(),
            userValidators: null,
            passwordValidators: [new PasswordValidator<AuthUser>()],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            services: null,
            NullLogger<UserManager<AuthUser>>.Instance);
    }
}
