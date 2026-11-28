using Common.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.UseCases.Roles.Create;
using Module.Auth.Application.UseCases.Roles.GetById;
using Module.Auth.Domain.Entities;

namespace Test.Auth.Roles;

public class GetRoleTests
{
    [Fact]
    public async Task Execute_ShouldReturnRole_WithClaims()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var roleId = Guid.NewGuid();
        dbContext.Roles.Add(new AuthRole
        {
            Id = roleId,
            Name = "Manager",
            NormalizedName = "MANAGER",
            TenantId = tenantId,
        });
        dbContext.RoleClaims.Add(new IdentityRoleClaim<Guid> { RoleId = roleId, ClaimType = "permission", ClaimValue = "products.read" });
        dbContext.RoleClaims.Add(new IdentityRoleClaim<Guid> { RoleId = roleId, ClaimType = "permission", ClaimValue = "pos.create" });
        await dbContext.SaveChangesAsync();

        var sut = new GetRoleById(dbContext);
        var result = await sut.Execute(roleId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(roleId, result.Value.Id);
        Assert.Equal("Manager", result.Value.Name);
        Assert.Equal(2, result.Value.Permissions.Count);
        Assert.Contains("products.read", result.Value.Permissions);
        Assert.Contains("pos.create", result.Value.Permissions);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenRoleNotFound()
    {
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext();
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var sut = new GetRoleById(dbContext);
        var result = await sut.Execute(Guid.NewGuid());

        Assert.Equal(GetRoleByIdErrors.RoleNotFound, result.Error);
    }

    [Fact]
    public async Task Execute_ShouldReturn_OnlyOwnTenantRoles()
    {
        var dbName = $"GetRole_{Guid.NewGuid()}";
        var tenantAId = Guid.NewGuid();
        var tenantBId = Guid.NewGuid();
        var roleAId = Guid.NewGuid();
        var roleBId = Guid.NewGuid();

        var contextA = TestAuthDbContextFactory.CreateTenantContext(tenantAId);
        using (var dbA = TestAuthDbContextFactory.Create(contextA, dbName))
        {
            dbA.Roles.Add(new AuthRole { Id = roleAId, Name = "Role A", NormalizedName = "ROLE A", TenantId = tenantAId });
            await dbA.SaveChangesAsync();
        }

        var contextB = TestAuthDbContextFactory.CreateTenantContext(tenantBId);
        using (var dbB = TestAuthDbContextFactory.Create(contextB, dbName))
        {
            dbB.Roles.Add(new AuthRole { Id = roleBId, Name = "Role B", NormalizedName = "ROLE B", TenantId = tenantBId });
            await dbB.SaveChangesAsync();
        }

        using (var dbReadA = TestAuthDbContextFactory.Create(contextA, dbName))
        {
            var sutA = new GetRoleById(dbReadA);
            var resultA = await sutA.Execute(roleAId);
            Assert.True(resultA.IsSuccess);
            Assert.Equal("Role A", resultA.Value.Name);

            var resultB = await sutA.Execute(roleBId);
            Assert.Equal(GetRoleByIdErrors.RoleNotFound, resultB.Error);
        }

        using (var dbReadB = TestAuthDbContextFactory.Create(contextB, dbName))
        {
            var sutB = new GetRoleById(dbReadB);
            var resultB = await sutB.Execute(roleBId);
            Assert.True(resultB.IsSuccess);
            Assert.Equal("Role B", resultB.Value.Name);

            var resultA = await sutB.Execute(roleAId);
            Assert.Equal(GetRoleByIdErrors.RoleNotFound, resultA.Error);
        }

        using (var dbAll = TestAuthDbContextFactory.Create(contextA, dbName))
        {
            var allRoles = await dbAll.Roles
                .IgnoreQueryFilters()
                .ToListAsync();
            Assert.Equal(2, allRoles.Count);
        }
    }
}
