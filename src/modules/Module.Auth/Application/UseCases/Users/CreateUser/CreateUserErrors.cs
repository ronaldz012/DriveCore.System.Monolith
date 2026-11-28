using Common.Utilities;

namespace Module.Auth.Application.UseCases.Users.CreateUser;

public static class CreateUserErrors
{
    public static readonly Error EmailTaken = new(ErrorCode.Conflict, "Email already taken");
    public static readonly Error BranchesNotFound = new(ErrorCode.NotFound, "One or more branches not found");
    public static readonly Error RoleNotFound = new(ErrorCode.NotFound, "Role not found");
    public static readonly Error RoleExceedsActorPermissions = new(ErrorCode.Forbidden, "Cannot assign a role with permissions you do not have");
}
