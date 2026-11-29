using Common.Domain;
using Microsoft.AspNetCore.Identity;

namespace Module.Auth.Domain.Entities;

// One role per user (AuthUser.RoleId). Permissions are loose "{feature}.{action}"
// strings stored as role claims (AspNetRoleClaims, ClaimType = "permission").
public class AuthRole : IdentityRole<Guid>, IMustHaveTenant
{
    public Guid TenantId { get; set; }
}
