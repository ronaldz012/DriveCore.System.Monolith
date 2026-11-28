using Common.Domain;
using Microsoft.AspNetCore.Identity;

namespace Module.Auth.Domain.Entities;

// New Identity user (slice 1). Parallel to the legacy Domain.User until the
// cutover migration: only the fields the login/authorization flow needs are
// mapped here. The legacy noise (AuthProvider, ExternalAuthId, tickets, CI,
// profile data) stays in the old table and dies with it.
public class AuthUser : IdentityUser<Guid>, IMustHaveTenant, ICreatedAt, ICreatedBy
{
    public Guid TenantId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public UserStatus Status { get; set; } = UserStatus.PendingPasswordSetup;
    public bool IsActive { get; set; } = true;
    public bool IsTenantOwner { get; set; }
    public Guid RoleId { get; set; }

    public AuthRole Role { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CreatedBy { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
}
