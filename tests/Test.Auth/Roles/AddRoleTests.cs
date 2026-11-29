using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Roles.Create;
using Module.Auth.Domain.Entities;

namespace Test.Auth.Roles;

public class AddRoleTests
{
    [Fact]
    public async Task Execute_ShouldCreateRole_WithPermissionClaims()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var sut = new AddRole(dbContext);

        var dto = new CreateRoleDto
        {
            Name = "Cajero",
            Permissions = ["products.read", "pos.read", "pos.create"],
        };

        var result = await sut.Execute(dto);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);

        var savedRole = await dbContext.Roles
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == result.Value);

        Assert.NotNull(savedRole);
        Assert.Equal("Cajero", savedRole.Name);
        Assert.Equal("CAJERO", savedRole.NormalizedName);
        Assert.Equal(tenantId, savedRole.TenantId);

        var savedClaims = await dbContext.RoleClaims
            .IgnoreQueryFilters()
            .Where(rc => rc.RoleId == result.Value && rc.ClaimType == "permission")
            .Select(rc => rc.ClaimValue!)
            .ToListAsync();

        Assert.Equal(3, savedClaims.Count);
        Assert.Contains("products.read", savedClaims);
        Assert.Contains("pos.read", savedClaims);
        Assert.Contains("pos.create", savedClaims);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenPermissionMalformed()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var sut = new AddRole(dbContext);

        var dto = new CreateRoleDto
        {
            Name = "BadRole",
            Permissions = ["products.read", "read"],
        };

        var result = await sut.Execute(dto);

        Assert.False(result.IsSuccess);
        Assert.Equal(AddRoleErrors.InvalidPermissionFormat, result.Error);
    }
}
