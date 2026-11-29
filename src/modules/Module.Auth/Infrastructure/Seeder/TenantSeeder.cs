using Common.Contracts.authentication;
using Common.Contracts.Seeder;
using Common.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Branches.CreateBranch;
using Module.Auth.Application.UseCases.Tenant;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Infrastructure.Seeder;

public class TenantSeeder(
    IAuthDbContext context,
    ITenantConnectionContext tenantConnectionContext,
    CreateBranch createBranch,
    UserManager<AuthUser> userManager,
    IOptions<SeederSettings> seederSettings) : IDataSeeder
{
    public int Order => 4;

    public async Task SeedAsync()
    {
        if (await context.Tenants.AnyAsync())
        {
            var existing = await context.Tenants
                .Include(t => t.TenantDataBase)
                .FirstAsync();
            tenantConnectionContext.TenantId = existing.Id;
            tenantConnectionContext.DatabaseName = existing.TenantDataBase.Name;
            tenantConnectionContext.Schema = existing.TenantDataBase.Schema;
            return;
        }

        var db = await context.TenantDatabases.FirstAsync(x => x.Name == "erp_db");
        var plan = await context.Plans.FirstAsync(p => p.Name == "Basic");

        var tenantId = Guid.NewGuid();
        var ownerUserId = Guid.NewGuid();

        tenantConnectionContext.TenantId = tenantId;
        tenantConnectionContext.DatabaseName = db.Name;
        tenantConnectionContext.Schema = db.Schema;

        // System roles (Owner + Administrador) and the plan's template roles,
        // all with permission claims derived from the Feature catalog.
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
            UserName = "admin",
            Email = "admin@drivecore.com",
            EmailConfirmed = true,
            FirstName = "Admin",
            LastName = "Admin",
            IsActive = true,
            LockoutEnabled = true,
            IsTenantOwner = true,
            RoleId = ownerRole.Id,
            CreatedBy = ownerUserId,
            CreatedByName = "Admin Admin",
            // Dev seed logs in directly; migrated users go through the
            // password-setup flow (their hashes were never portable).
            Status = UserStatus.Ready,
        };

        // UserManager sets SecurityStamp/ConcurrencyStamp, normalizes and
        // hashes the password — manual entity creation leaves the stamps NULL
        // and Identity blows up at login.
        var created = await userManager.CreateAsync(ownerUser, seederSettings.Value.AdminPassword);
        if (!created.Succeeded)
            throw new InvalidOperationException(
                $"Seeding owner user failed: {string.Join(", ", created.Errors.Select(e => e.Description))}");

        var tenant = Tenant.Create(tenantId, "default", db.Id, plan.Id, ownerUserId, ownerUserId, "Admin Admin");
        context.Tenants.Add(tenant);
        await context.SaveChangesAsync();

        var actor = new ActorContext(tenantId, ownerUserId, "Admin Admin", Guid.Empty, []);

        var mainBranchResult = await createBranch.Execute(actor, new CreateBranchRequest
        {
            Name = "Main Branch",
            Place = "Av. Principal 123",
            PhoneNumber = "000000000",
            Type = BranchType.PointOfSale
        });

        if (!mainBranchResult.IsSuccess)
            throw new InvalidOperationException(
                $"Seeding Main Branch failed: {mainBranchResult.Error?.Code} - {mainBranchResult.Error?.Message}");

        var secondaryBranchResult = await createBranch.Execute(actor, new CreateBranchRequest
        {
            Name = "Secondary Branch",
            Place = "Av. Secundaria 456",
            PhoneNumber = "000000001",
            Type = BranchType.Warehouse
        });

        if (!secondaryBranchResult.IsSuccess)
            throw new InvalidOperationException(
                $"Seeding Secondary Branch failed: {secondaryBranchResult.Error?.Code} - {secondaryBranchResult.Error?.Message}");

        // Branch access: the owner gets every branch automatically — createBranch
        // assigns the creator (no bypass exists anymore).
        await context.SaveChangesAsync();
    }
}
