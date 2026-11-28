using Common.Contracts.authentication;
using Common.Contracts.inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Tenant.Create;

using global::Common.Utilities;

public class CreateTenant(
    IAuthDbContext context,
    ITenantConnectionContext tenantConnectionContext,
    IDefaultCatalogProvisioner catalogProvisioner,
    ILogger<CreateTenant> logger)
{
    public async Task<Result<CreateTenantResponse>> ExecuteAsync(CreateTenantRequest request)
    {
        var db = await context.TenantDatabases.FirstOrDefaultAsync(x => x.Id == request.DatabaseId);
        if (db == null)
            return CreateTenantErrors.DatabaseNotFound;

        var displayNameExists = await context.Tenants.AnyAsync(x => x.DisplayName == request.DisplayName);
        if (displayNameExists)
            return CreateTenantErrors.TenantAlreadyExists;

        var plan = await context.Plans.FirstOrDefaultAsync(p => p.Id == request.PlanId);
        if (plan == null)
            return CreateTenantErrors.PlanNotFound;

        using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            var tenantId = Guid.NewGuid();
            var ownerUserId = Guid.NewGuid();
            var mainBranchId = Guid.NewGuid();

            tenantConnectionContext.TenantId = tenantId;

            // System roles: Owner + Administrador carry every permission
            // derived from the Feature catalog; plan templates seed the
            // business roles (Vendedor, Almacenero, Supervisor).
            var features = await context.Features.ToListAsync();
            var allClaims = SystemRoleFactory.AllPermissionsFromFeatures(features);

            var ownerRole = SystemRoleFactory.Create(SystemRoleFactory.OwnerName, tenantId, allClaims);
            var adminRole = SystemRoleFactory.Create(SystemRoleFactory.AdministradorName, tenantId, allClaims);
            context.AuthRoles.Add(ownerRole);
            context.AuthRoles.Add(adminRole);
            context.RoleClaims.AddRange(SystemRoleFactory.ClaimsFor(ownerRole.Id, allClaims));
            context.RoleClaims.AddRange(SystemRoleFactory.ClaimsFor(adminRole.Id, allClaims));

            foreach (var roleTemplate in plan.DefaultRolesTemplate)
            {
                var role = SystemRoleFactory.Create(roleTemplate.Name, tenantId, []);
                context.AuthRoles.Add(role);
                context.RoleClaims.AddRange(SystemRoleFactory.ClaimsFor(
                    role.Id,
                    SystemRoleFactory.PermissionsFromTemplate(roleTemplate)));
            }

            var ownerUser = new AuthUser
            {
                Id = ownerUserId,
                UserName = request.OwnerEmail.Trim(),
                NormalizedUserName = request.OwnerEmail.Trim().ToUpperInvariant(),
                Email = request.OwnerEmail.Trim(),
                NormalizedEmail = request.OwnerEmail.Trim().ToUpperInvariant(),
                EmailConfirmed = true,
                FirstName = request.OwnerUserName,
                LastName = string.Empty,
                Status = UserStatus.PendingPasswordSetup,
                IsActive = true,
                IsTenantOwner = true,
                RoleId = ownerRole.Id,
                CreatedBy = ownerUserId,
                CreatedByName = request.OwnerUserName,
            };
            context.AuthUsers.Add(ownerUser);

            var tenant = global::Module.Auth.Domain.Tenant.Create(tenantId, request.DisplayName, db.Id, plan.Id, ownerUserId, ownerUserId, request.OwnerUserName);
            context.Tenants.Add(tenant);

            var branchFeatureKeys = BranchFeatureKeysResolver.Resolve(plan.AllowedFeatureKeys, BranchType.PointOfSale, features.Select(f => new FeatureModuleInfo(f.Key, f.Module)));

            var mainBranch = Branch.Create(mainBranchId, request.BranchName, request.BranchPlace, request.BranchPhoneNumber, BranchType.PointOfSale, ownerUserId, request.OwnerUserName);
            mainBranch.AllowedFeatureKeys = branchFeatureKeys;
            context.Branches.Add(mainBranch);

            context.UserBranches.Add(new UserBranch
            {
                UserId = ownerUserId,
                BranchId = mainBranchId,
                CreatedBy = ownerUserId,
                CreatedByName = request.OwnerUserName,
            });

            await context.SaveChangesAsync();
            await transaction.CommitAsync();

            try
            {
                await catalogProvisioner.SeedAsync(
                    tenantId,
                    ownerUserId,
                    request.OwnerUserName,
                    plan.DefaultCatalogTemplate ?? Common.Contracts.inventory.DefaultCatalogTemplates.Basic);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error seeding default catalog for tenant {TenantId}", tenantId);
            }

            return new CreateTenantResponse(request.DisplayName);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }
}
