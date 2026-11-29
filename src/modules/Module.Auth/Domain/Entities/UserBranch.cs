using Common.Domain;

namespace Module.Auth.Domain.Entities;

// Branch access assigned directly to the user, independent of the role.
// Replaces UserBranchRole (user, branch, role) from the legacy model.
public class UserBranch : IMustHaveTenant, ICreatedAt, ICreatedBy, ISoftDelete
{
    public Guid UserId { get; set; }
    public Guid BranchId { get; set; }
    public Guid TenantId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CreatedBy { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }
    public string? DeletedByName { get; set; }

    public AuthUser User { get; set; } = null!;
    public Branch Branch { get; set; } = null!;
}
