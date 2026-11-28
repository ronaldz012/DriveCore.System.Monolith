using Module.Auth.Domain;

namespace Module.Auth.Application.UseCases.Users.GetUserDetails;

public class GetUserDetailsResponse
{
    public Guid Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}".Trim();
    public Guid RoleId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public UserStatus Status { get; set; }
    public bool IsActive { get; set; }
    public bool IsTenantOwner { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<UserBranchDetailDto> Branches { get; set; } = [];
}

public class UserBranchDetailDto
{
    public Guid BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
}
