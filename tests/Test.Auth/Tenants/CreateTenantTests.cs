using Common.Contracts.authentication;
using Common.Contracts.inventory;
using Common.Utilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Tenant.Create;
using Module.Auth.Domain;
using Module.Auth.Infrastructure.Persistence;
using Moq;

namespace Test.Auth.Tenants;

public class CreateTenantTests
{
    [Fact]
    public async Task ExecuteAsync_ShouldReturnError_WhenDatabaseNotFound()
    {
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext();
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);
        var sut = CreateSut(dbContext, tenantContext);

        var request = new CreateTenantRequest(
            "Test Tenant", "owner@test.com", Guid.NewGuid(),
            "owner", "Main Branch", "Some Place", "123456789", Guid.NewGuid());

        var result = await sut.ExecuteAsync(request);

        Assert.Equal(CreateTenantErrors.DatabaseNotFound, result.Error);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReturnError_WhenDisplayNameAlreadyExists()
    {
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext();
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var databaseId = Guid.NewGuid();
        dbContext.TenantDatabases.Add(new TenantDataBase { Id = databaseId, Name = "TestDB", Description = "Test database", Schema = "test" });

        var planId = Guid.NewGuid();
        dbContext.Plans.Add(new Plan { Id = planId, Name = "Basic", DefaultRolesTemplate = [] });

        dbContext.Tenants.Add(new Tenant
        {
            Id = Guid.NewGuid(),
            DisplayName = "Existing Tenant",
            DataBaseId = databaseId,
            PlanId = planId,
            OwnerId = Guid.NewGuid()
        });
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext, tenantContext);

        var request = new CreateTenantRequest(
            "Existing Tenant", "owner@test.com", databaseId,
            "owner", "Main Branch", "Some Place", "123456789", planId);

        var result = await sut.ExecuteAsync(request);

        Assert.Equal(CreateTenantErrors.TenantAlreadyExists, result.Error);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReturnError_WhenPlanNotFound()
    {
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext();
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var databaseId = Guid.NewGuid();
        dbContext.TenantDatabases.Add(new TenantDataBase { Id = databaseId, Name = "TestDB", Description = "Test database", Schema = "test" });
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext, tenantContext);

        var request = new CreateTenantRequest(
            "New Tenant", "owner@test.com", databaseId,
            "owner", "Main Branch", "Some Place", "123456789", Guid.NewGuid());

        var result = await sut.ExecuteAsync(request);

        Assert.Equal(CreateTenantErrors.PlanNotFound, result.Error);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldCreateTenantOwnerRolesAndBranchAccess()
    {
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext();
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var databaseId = Guid.NewGuid();
        dbContext.TenantDatabases.Add(new TenantDataBase { Id = databaseId, Name = "TestDB", Description = "Test database", Schema = "test" });

        dbContext.Features.Add(new Feature
        {
            Key = "products",
            DisplayName = "Products",
            Route = "/products",
            Module = global::Module.Auth.Domain.Module.Inventory,
            IsMenu = true,
            AvailableActions =
            [
                new FeatureAction { Key = "read", DisplayName = "Ver" },
                new FeatureAction { Key = "create", DisplayName = "Crear" },
            ]
        });

        var planId = Guid.NewGuid();
        dbContext.Plans.Add(new Plan
        {
            Id = planId,
            Name = "Basic",
            AllowedFeatureKeys = ["products"],
            DefaultRolesTemplate =
            [
                new DefaultRoleTemplate
                {
                    Name = "Vendedor",
                    Description = "Sales role",
                    Permissions =
                    [
                        new DefaultRolePermissionTemplate
                        {
                            FeatureKey = "products",
                            Actions = ["read"]
                        }
                    ]
                }
            ]
        });
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext, tenantContext);

        var request = new CreateTenantRequest(
            "New Tenant", "owner@test.com", databaseId,
            "owner", "Main Branch", "Some Place", "123456789", planId);

        var result = await sut.ExecuteAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("New Tenant", result.Value.DisplayName);

        var savedTenant = await dbContext.Tenants.FirstOrDefaultAsync(t => t.DisplayName == "New Tenant");
        Assert.NotNull(savedTenant);

        // Owner user: pending password setup, anchored to the tenant.
        var owner = await dbContext.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.IsTenantOwner);
        Assert.NotNull(owner);
        Assert.True(owner.IsTenantOwner);
        Assert.Equal(UserStatus.PendingPasswordSetup, owner.Status);
        Assert.Equal(savedTenant.Id, owner.TenantId);

        // Owner role holds every business claim plus the admin claims.
        var ownerRole = await dbContext.Roles
            .IgnoreQueryFilters()
            .FirstAsync(r => r.Id == owner.RoleId);
        Assert.Equal("Owner", ownerRole.Name);

        var ownerClaims = await dbContext.RoleClaims
            .IgnoreQueryFilters()
            .Where(rc => rc.RoleId == ownerRole.Id && rc.ClaimType == "permission")
            .Select(rc => rc.ClaimValue!)
            .ToListAsync();
        Assert.Contains("products.read", ownerClaims);
        Assert.Contains("products.create", ownerClaims);
        Assert.Contains("users.create", ownerClaims);
        Assert.Contains("roles.manage", ownerClaims);

        // Template role with expanded claims.
        var vendedor = await dbContext.Roles
            .IgnoreQueryFilters()
            .FirstAsync(r => r.Name == "Vendedor" && r.TenantId == savedTenant.Id);
        var vendedorClaims = await dbContext.RoleClaims
            .IgnoreQueryFilters()
            .Where(rc => rc.RoleId == vendedor.Id && rc.ClaimType == "permission")
            .Select(rc => rc.ClaimValue!)
            .ToListAsync();
        Assert.Equal(["products.read"], vendedorClaims);

        // Main branch + owner access to it.
        var savedBranch = await dbContext.Branches
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.TenantId == savedTenant.Id);
        Assert.NotNull(savedBranch);
        Assert.Equal("Main Branch", savedBranch.Name);

        var ownerBranches = await dbContext.UserBranches
            .IgnoreQueryFilters()
            .Where(ub => ub.UserId == owner.Id)
            .ToListAsync();
        var membership = Assert.Single(ownerBranches);
        Assert.Equal(savedBranch.Id, membership.BranchId);
    }

    private static CreateTenant CreateSut(AuthDbContext dbContext, ITenantConnectionContext tenantConnectionContext)
    {
        return new CreateTenant(
            dbContext,
            tenantConnectionContext,
            TestUserManager.Create(dbContext),
            Mock.Of<IDefaultCatalogProvisioner>(),
            Mock.Of<ILogger<CreateTenant>>());
    }
}
