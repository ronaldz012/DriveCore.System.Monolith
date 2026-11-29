using System.ComponentModel.DataAnnotations;

namespace Module.Auth.Application.UseCases.Users.CreateUser;

public class CreateUserRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(3)]
    public string FirstName { get; set; } = string.Empty;

    [Required, MinLength(3)]
    public string LastName { get; set; } = string.Empty;

    [Required]
    public Guid RoleId { get; set; }

    public List<Guid> BranchIds { get; set; } = [];
}
