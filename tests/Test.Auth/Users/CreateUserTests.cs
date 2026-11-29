using Common.Contracts.authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Users.CreateUser;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Test.Auth.Users;

public class CreateUserTests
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

    [Fact]
    public async Task Execute_ShouldCreateUser_WithRoleAndBranches()
    {
        var tenantId = Guid.NewGuid();
        var branchId = Guid.NewGuid();

        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "products.read", "pos.create");
        var roleId = SeedRole(dbContext, tenantId, "products.read");
        dbContext.Branches.Add(new Branch { Id = branchId, Name = "Branch", Place = "X", PhoneNumber = "123", CreatedAt = DateTime.UtcNow, TenantId = tenantId });
        await dbContext.SaveChangesAsync();

        var sut = new CreateUser(dbContext, TestUserManager.Create(dbContext));
        var actor = new ActorContext(tenantId, actorId, "Actor User", branchId, [branchId]);

        var request = new CreateUserRequest
        {
            Email = "employee@test.com",
            FirstName = "John",
            LastName = "Doe",
            RoleId = roleId,
            BranchIds = [branchId],
        };

        var result = await sut.Execute(actor, request);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value.UserId);

        var savedUser = await dbContext.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email == "employee@test.com");

        Assert.NotNull(savedUser);
        Assert.Equal(UserStatus.PendingPasswordSetup, savedUser.Status);
        Assert.Equal(tenantId, savedUser.TenantId);
        Assert.Equal(roleId, savedUser.RoleId);
        Assert.Equal("employee@test.com", savedUser.UserName);
        Assert.Equal("EMPLOYEE@TEST.COM", savedUser.NormalizedEmail);
        Assert.Equal("John", savedUser.FirstName);
        Assert.Equal("Doe", savedUser.LastName);
        Assert.True(savedUser.IsActive);

        var savedBranches = await dbContext.UserBranches
            .IgnoreQueryFilters()
            .Where(ub => ub.UserId == savedUser.Id)
            .ToListAsync();

        var membership = Assert.Single(savedBranches);
        Assert.Equal(branchId, membership.BranchId);
        Assert.Equal(tenantId, membership.TenantId);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenEmailTaken()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "users.create");
        dbContext.Users.Add(new AuthUser
        {
            Id = Guid.NewGuid(),
            UserName = "existing@test.com",
            Email = "existing@test.com",
            NormalizedEmail = "EXISTING@TEST.COM",
            FirstName = "Jane",
            LastName = "Smith",
            RoleId = Guid.NewGuid(),
            TenantId = tenantId,
            Status = UserStatus.Ready,
            IsActive = true,
        });
        await dbContext.SaveChangesAsync();

        var sut = new CreateUser(dbContext, TestUserManager.Create(dbContext));
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, new CreateUserRequest
        {
            Email = "existing@test.com",
            FirstName = "Jane",
            LastName = "Smith",
            RoleId = Guid.NewGuid(),
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(CreateUserErrors.EmailTaken, result.Error);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenRoleNotFound()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        var (_, actorId) = SeedActor(dbContext, tenantId, "users.create");
        await dbContext.SaveChangesAsync();

        var sut = new CreateUser(dbContext, TestUserManager.Create(dbContext));
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, new CreateUserRequest
        {
            Email = "employee@test.com",
            FirstName = "John",
            LastName = "Doe",
            RoleId = Guid.NewGuid(),
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(CreateUserErrors.RoleNotFound, result.Error);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenBranchesNotFound()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        // The actor holds every claim of the target role so the escalation
        // guard passes and the branch validation is what fails.
        var (_, actorId) = SeedActor(dbContext, tenantId, "products.read");
        var roleId = SeedRole(dbContext, tenantId, "products.read");
        await dbContext.SaveChangesAsync();

        var sut = new CreateUser(dbContext, TestUserManager.Create(dbContext));
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, new CreateUserRequest
        {
            Email = "employee@test.com",
            FirstName = "John",
            LastName = "Doe",
            RoleId = roleId,
            BranchIds = [Guid.NewGuid()],
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(CreateUserErrors.BranchesNotFound, result.Error);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenRoleExceedsActorPermissions()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var dbContext = TestAuthDbContextFactory.Create(tenantContext);

        // The actor only holds products.read; the target role also needs
        // users.create — granting it would escalate privileges.
        var (_, actorId) = SeedActor(dbContext, tenantId, "products.read");
        var roleId = SeedRole(dbContext, tenantId, "products.read", "users.create");
        await dbContext.SaveChangesAsync();

        var sut = new CreateUser(dbContext, TestUserManager.Create(dbContext));
        var actor = new ActorContext(tenantId, actorId, "Actor User", Guid.Empty, []);

        var result = await sut.Execute(actor, new CreateUserRequest
        {
            Email = "employee@test.com",
            FirstName = "John",
            LastName = "Doe",
            RoleId = roleId,
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(CreateUserErrors.RoleExceedsActorPermissions, result.Error);
    }
}
