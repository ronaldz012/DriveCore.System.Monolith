using Common.Utilities;
using Module.Auth.Domain;

namespace Module.Auth.Application.UseCases.Users.GetAllUsers;

public class GetUser
{
    public Guid Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public Guid RoleId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public UserStatus Status { get; set; }
    public bool IsActive { get; set; }
    public bool IsTenantOwner { get; set; }
}

public class GetUsersResponse : PagedResultDto<GetUser>
{
    public int ActiveUsers { get; set; }
}
