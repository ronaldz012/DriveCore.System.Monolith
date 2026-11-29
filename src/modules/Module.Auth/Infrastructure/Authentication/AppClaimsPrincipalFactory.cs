using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Infrastructure.Authentication;

// Adds the tenantId claim to the cookie principal so TenantMiddleware can
// resolve the connection without any DB lookup.
public class AppClaimsPrincipalFactory(
    UserManager<AuthUser> userManager,
    RoleManager<AuthRole> roleManager,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AuthUser, AuthRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AuthUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim("tenantId", user.TenantId.ToString()));
        return identity;
    }
}
