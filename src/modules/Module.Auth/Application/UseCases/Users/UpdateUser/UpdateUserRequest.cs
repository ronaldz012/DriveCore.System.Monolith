using System.ComponentModel.DataAnnotations;

namespace Module.Auth.Application.UseCases.Users.UpdateUser;

public class UpdateUserRequest
{
    [MinLength(3)]
    public string? FirstName { get; set; }

    [MinLength(3)]
    public string? LastName { get; set; }

    public Guid? RoleId { get; set; }

    public List<Guid>? BranchIds { get; set; }
}
