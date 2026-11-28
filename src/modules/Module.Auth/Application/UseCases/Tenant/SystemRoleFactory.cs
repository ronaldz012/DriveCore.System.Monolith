using Microsoft.AspNetCore.Identity;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Tenant;

// Builds the seeded role set of a tenant from the Feature catalog plus the
// plan templates: business permissions are derived from
// Feature.AvailableActions, so a new action in the catalog flows into the
// system roles without touching this code.
public static class SystemRoleFactory
{
    public const string OwnerName = "Owner";
    public const string AdministradorName = "Administrador";
    public const string ClaimType = "permission";

    public static readonly string[] AdminClaims =
    [
        "users.read", "users.create", "users.update", "users.password_reset",
        "roles.read", "roles.manage",
        "branches.read", "branches.create", "branches.update",
        "tenants.plan",
    ];

    public static List<string> AllPermissionsFromFeatures(IEnumerable<Feature> features) =>
        features
            .SelectMany(f => f.AvailableActions.Select(a => $"{f.Key}.{a.Key}"))
            .Concat(AdminClaims)
            .Distinct()
            .ToList();

    public static List<string> PermissionsFromTemplate(DefaultRoleTemplate template) =>
        template.Permissions
            .SelectMany(p => p.Actions.Select(a => $"{p.FeatureKey}.{a}"))
            .Distinct()
            .ToList();

    public static AuthRole Create(string name, Guid tenantId, IEnumerable<string> permissions)
    {
        return new AuthRole
        {
            Id = Guid.NewGuid(),
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            TenantId = tenantId,
        };
    }

    public static List<IdentityRoleClaim<Guid>> ClaimsFor(Guid roleId, IEnumerable<string> permissions) =>
        permissions
            .Select(p => new IdentityRoleClaim<Guid>
            {
                RoleId = roleId,
                ClaimType = ClaimType,
                ClaimValue = p,
            })
            .ToList();
}
