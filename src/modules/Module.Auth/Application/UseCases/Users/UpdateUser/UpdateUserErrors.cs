using Common.Utilities;

namespace Module.Auth.Application.UseCases.Users.UpdateUser;

public static class UpdateUserErrors
{
    public static readonly Error UserNotFound = new(ErrorCode.NotFound, "User not found");
    public static readonly Error BranchesNotFound = new(ErrorCode.NotFound, "One or more branches not found");
    public static readonly Error RoleNotFound = new(ErrorCode.NotFound, "Role not found");
    public static readonly Error RoleExceedsActorPermissions = new(ErrorCode.Forbidden, "Cannot assign a role with permissions you do not have");
    public static readonly Error CannotChangeTenantOwnerRole = new(ErrorCode.Forbidden, "The tenant owner's role cannot be changed");
}
