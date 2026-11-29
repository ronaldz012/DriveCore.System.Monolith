namespace Module.Auth.Application.UseCases.Roles.GetById;

public class RoleDetailsDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<string> Permissions { get; set; } = [];
}
