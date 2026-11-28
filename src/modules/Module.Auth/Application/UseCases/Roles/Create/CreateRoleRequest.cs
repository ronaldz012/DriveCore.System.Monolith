using System.ComponentModel.DataAnnotations;

namespace Module.Auth.Application.UseCases.Roles.Create;

public class CreateRoleDto
{
    [Required, MinLength(3)]
    public string Name { get; set; } = string.Empty;

    // Loose "{feature}.{action}" strings — stored as role claims, no catalog.
    public List<string> Permissions { get; set; } = [];
}
