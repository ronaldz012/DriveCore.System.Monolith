using Common.Contracts.authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Users.UpdateUser;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Test.Auth.Users;

public class UpdateUserTests
{
    private static (Guid RoleId, Guid ActorUserId) SeedActor(
        IAuthDbContext dbContext, Guid tenantId, params string[] claims)
    {
        var roleId = Guid.NewGuid();
        dbContext.AuthRoles.Add(new AuthRole
        {
            Id = roleId,
            Name = "ActorRole",
            NormalizedName = "ACTORROLE",
            TenantId = tenantId,
        });

        foreach (var claim in claims)
        {
            dbContext.RoleClaims.Add(new IdentityRoleClaim<Guid>
            {
                RoleId = roleId,
                ClaimType = "permission",
                ClaimValue = claim,
            });
        }

        var actorId = Guid.NewGuid();
        dbContext.AuthUsers.Add(new AuthUser
        {
            Id = actorId,
            UserName = "actor@test.com",
            Email = "actor@test.com",
            FirstName = "Actor",
            LastName = "User",
            Status = UserStatus.Ready,
            IsActive = true,
            RoleId = roleId,
            TenantId = tenantId,
        });

        return (roleId, actorId);
    }

    private static Guid SeedRole(IAuthDbContext dbContext, Guid tenantId, params string[] claims)
    {
        var roleId = Guid.NewGuid();
        dbContext.AuthRoles.Add(new AuthRole
        {
            Id = roleId,
            Name = $"Role{roleId.ToString()[..8]}",
            NormalizedName = $"ROLE{roleId.ToString()[..8]}",
            TenantId = tenantId,
        });

        foreach (var claim in claims)
        {
            dbContext.RoleClaims.Add(new IdentityRoleClaim<Guid>
            {
                RoleId = roleId,
                ClaimType = "permission",
                ClaimValue = claim,
            });
        }

        return roleId;
    }

    private static Guid SeedUser(IAuthDbContext dbContext, Guid tenantId, Guid roleId, bool isTenantOwner = false)
    {
        var userId = Guid.NewGuid();
        dbContext.AuthUsers.Add(new AuthUser
        {
            Id = userId,
            UserName = $"user{userId.ToString()[..8]}@test.com",
            Email = $"user{userId.ToString()[..8]}@test.com",
            FirstName = "John",
            LastName = "Doe",
            Status = UserStatus.Ready,
            IsActive = true,
            IsTenantOwner = isTenantOwner,
            RoleId = roleId,
            TenantId = tenantId,
        });
        return userId;
    }

    private static UpdateUser CreateSut(IAuthDbContext dbContext, FakeSessionStateService? session = null)
        => new(dbContext, session ?? new FakeSessionStateService());

    [Fact]
    public async Task Execute_ShouldUpdateProfile()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "users.update");
        var userId = SeedUser(dbContext, tenantId, Guid.NewGuid());
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext);
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, userId, new UpdateUserRequest
        {
            FirstName = "Jane",
            LastName = "Smith",
        });

        Assert.True(result.IsSuccess);
        var saved = await dbContext.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == userId);
        Assert.Equal("Jane", saved.FirstName);
        Assert.Equal("Smith", saved.LastName);
    }

    [Fact]
    public async Task Execute_ShouldChangeRole_WhenActorHoldsItsPermissions()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "products.read", "users.create");
        var oldRoleId = SeedRole(dbContext, tenantId, "products.read");
        var newRoleId = SeedRole(dbContext, tenantId, "products.read", "users.create");
        var userId = SeedUser(dbContext, tenantId, oldRoleId);
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext);
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, userId, new UpdateUserRequest { RoleId = newRoleId });

        Assert.True(result.IsSuccess);
        var saved = await dbContext.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == userId);
        Assert.Equal(newRoleId, saved.RoleId);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenRoleExceedsActorPermissions()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "products.read");
        var oldRoleId = SeedRole(dbContext, tenantId, "products.read");
        var newRoleId = SeedRole(dbContext, tenantId, "products.read", "users.create");
        var userId = SeedUser(dbContext, tenantId, oldRoleId);
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext);
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, userId, new UpdateUserRequest { RoleId = newRoleId });

        Assert.False(result.IsSuccess);
        Assert.Equal(UpdateUserErrors.RoleExceedsActorPermissions, result.Error);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenTargetIsTenantOwner()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "products.read", "users.create");
        var ownerRoleId = SeedRole(dbContext, tenantId, "products.read");
        var newRoleId = SeedRole(dbContext, tenantId, "products.read");
        var ownerId = SeedUser(dbContext, tenantId, ownerRoleId, isTenantOwner: true);
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext);
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, ownerId, new UpdateUserRequest { RoleId = newRoleId });

        Assert.False(result.IsSuccess);
        Assert.Equal(UpdateUserErrors.CannotChangeTenantOwnerRole, result.Error);
    }

    [Fact]
    public async Task Execute_ShouldReplaceBranches()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "users.update");
        var roleId = SeedRole(dbContext, tenantId, "products.read");
        var userId = SeedUser(dbContext, tenantId, roleId);

        var branch1 = Guid.NewGuid();
        var branch2 = Guid.NewGuid();
        var branch3 = Guid.NewGuid();

        dbContext.Branches.Add(new Branch { Id = branch1, Name = "B1", Place = "X", PhoneNumber = "1", CreatedAt = DateTime.UtcNow, TenantId = tenantId });
        dbContext.Branches.Add(new Branch { Id = branch2, Name = "B2", Place = "X", PhoneNumber = "2", CreatedAt = DateTime.UtcNow, TenantId = tenantId });
        dbContext.Branches.Add(new Branch { Id = branch3, Name = "B3", Place = "X", PhoneNumber = "3", CreatedAt = DateTime.UtcNow, TenantId = tenantId });
        dbContext.UserBranches.Add(new UserBranch { UserId = userId, BranchId = branch1, TenantId = tenantId });
        dbContext.UserBranches.Add(new UserBranch { UserId = userId, BranchId = branch2, TenantId = tenantId });
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext);
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        // keep branch1, drop branch2, add branch3
        var result = await sut.Execute(actor, userId, new UpdateUserRequest
        {
            BranchIds = [branch1, branch3],
        });

        Assert.True(result.IsSuccess);
        var saved = await dbContext.UserBranches.IgnoreQueryFilters()
            .Where(ub => ub.UserId == userId)
            .ToListAsync();

        Assert.Equal(2, saved.Count);
        Assert.Contains(saved, ub => ub.BranchId == branch1);
        Assert.Contains(saved, ub => ub.BranchId == branch3);
        Assert.DoesNotContain(saved, ub => ub.BranchId == branch2);
    }

    [Fact]
    public async Task Execute_ShouldInvalidateSession()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "users.update");
        var roleId = SeedRole(dbContext, tenantId, "products.read");
        var userId = SeedUser(dbContext, tenantId, roleId);
        await dbContext.SaveChangesAsync();

        var session = new FakeSessionStateService();
        var sut = CreateSut(dbContext, session);
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, userId, new UpdateUserRequest { FirstName = "Jane" });

        Assert.True(result.IsSuccess);
        Assert.Equal(1, session.InvalidateUserCalls);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenUserNotFound()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "users.update");
        await dbContext.SaveChangesAsync();

        var sut = CreateSut(dbContext);
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, Guid.NewGuid(), new UpdateUserRequest { FirstName = "Jane" });

        Assert.False(result.IsSuccess);
        Assert.Equal(UpdateUserErrors.UserNotFound, result.Error);
    }
}
