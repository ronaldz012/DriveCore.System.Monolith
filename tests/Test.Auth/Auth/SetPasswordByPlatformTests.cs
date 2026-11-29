using Common.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.UseCases.Auth.SetPasswordByPlatform;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;
using Module.Auth.Infrastructure.Persistence;

namespace Test.Auth.Auth;

public class SetPasswordByPlatformTests
{
    private static Guid SeedUser(
        AuthDbContext db,
        Guid tenantId,
        string email,
        string? passwordHash = null,
        UserStatus status = UserStatus.Ready,
        bool isActive = true,
        bool lockedOut = false)
    {
        var userId = Guid.NewGuid();
        db.Users.Add(new AuthUser
        {
            Id = userId,
            UserName = email,
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            FirstName = "Test",
            LastName = "User",
            PasswordHash = passwordHash,
            Status = status,
            IsActive = isActive,
            LockoutEnabled = true,
            RoleId = Guid.NewGuid(),
            TenantId = tenantId,
            SecurityStamp = Guid.NewGuid().ToString(),
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            AccessFailedCount = lockedOut ? 5 : 0,
            LockoutEnd = lockedOut ? DateTimeOffset.UtcNow.AddMinutes(10) : null,
        });
        return userId;
    }

    [Fact]
    public async Task Execute_ShouldSetPassword_ClearLockout_AndActivateStatus()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var db = TestAuthDbContextFactory.Create(tenantContext);

        var userId = SeedUser(db, tenantId, "owner@test.com",
            status: UserStatus.PendingPasswordSetup, lockedOut: true);
        await db.SaveChangesAsync();

        var userManager = TestUserManager.Create(db);
        var sut = new SetPasswordByPlatform(userManager, db);

        var result = await sut.Execute(new SetPasswordRequest
        {
            Email = "owner@test.com",
            NewPassword = "Rescue@2026",
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(userId, result.Value.UserId);

        var saved = await db.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == userId);

        // Password verifies with Identity's own hasher.
        Assert.True(await userManager.CheckPasswordAsync(saved, "Rescue@2026"));
        Assert.Equal(UserStatus.Ready, saved.Status);
        Assert.Equal(0, saved.AccessFailedCount);
        Assert.Null(saved.LockoutEnd);
    }

    [Fact]
    public async Task Execute_ShouldReplaceExistingPassword()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var db = TestAuthDbContextFactory.Create(tenantContext);

        var userId = SeedUser(db, tenantId, "user@test.com");
        await db.SaveChangesAsync();

        var userManager = TestUserManager.Create(db);
        await userManager.AddPasswordAsync(
            await db.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == userId), "Vieja@2026");

        var sut = new SetPasswordByPlatform(userManager, db);

        var result = await sut.Execute(new SetPasswordRequest
        {
            Email = "user@test.com",
            NewPassword = "Nueva@2026",
        });

        Assert.True(result.IsSuccess);

        var saved = await db.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == userId);
        Assert.True(await userManager.CheckPasswordAsync(saved, "Nueva@2026"));
        Assert.False(await userManager.CheckPasswordAsync(saved, "Vieja@2026"));
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenUserNotFound()
    {
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext();
        using var db = TestAuthDbContextFactory.Create(tenantContext);

        var sut = new SetPasswordByPlatform(TestUserManager.Create(db), db);

        var result = await sut.Execute(new SetPasswordRequest
        {
            Email = "nadie@test.com",
            NewPassword = "Rescue@2026",
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(SetPasswordByPlatformErrors.UserNotFound, result.Error);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenUserInactive()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var db = TestAuthDbContextFactory.Create(tenantContext);

        SeedUser(db, tenantId, "inactivo@test.com", isActive: false);
        await db.SaveChangesAsync();

        var sut = new SetPasswordByPlatform(TestUserManager.Create(db), db);

        var result = await sut.Execute(new SetPasswordRequest
        {
            Email = "inactivo@test.com",
            NewPassword = "Rescue@2026",
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(SetPasswordByPlatformErrors.UserInactive, result.Error);
    }

    [Fact]
    public async Task Execute_ShouldReturnError_WhenPasswordTooShort()
    {
        var tenantId = Guid.NewGuid();
        var tenantContext = TestAuthDbContextFactory.CreateTenantContext(tenantId);
        using var db = TestAuthDbContextFactory.Create(tenantContext);

        SeedUser(db, tenantId, "owner@test.com");
        await db.SaveChangesAsync();

        var sut = new SetPasswordByPlatform(TestUserManager.Create(db), db);

        var result = await sut.Execute(new SetPasswordRequest
        {
            Email = "owner@test.com",
            NewPassword = "corta",
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCode.ValidationError, result.Error.Code);
    }
}
