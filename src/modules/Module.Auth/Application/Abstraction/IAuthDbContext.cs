using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.Abstraction;

public interface IAuthDbContext
{
    DbSet<Feature> Features { get; }
    DbSet<TenantDataBase> TenantDatabases { get; }
    DbSet<Plan> Plans { get; }
    DbSet<Tenant> Tenants { get; }
    DbSet<User> Users { get; }
    DbSet<Role> Roles { get; }
    DbSet<Branch> Branches { get; }
    DbSet<UserBranchRole> UserBranchRoles { get; }
    DbSet<RoleFeaturePermission> RoleFeaturePermissions { get; }

    // New model
    DbSet<AuthUser> AuthUsers { get; }
    DbSet<AuthRole> AuthRoles { get; }
    DbSet<UserBranch> UserBranches { get; }
    DbSet<IdentityRoleClaim<Guid>> RoleClaims { get; }

    DatabaseFacade Database { get; }

    EntityEntry<TEntity> Add<TEntity>(TEntity entity)
        where TEntity : class;

    ValueTask<EntityEntry<TEntity>> AddAsync<TEntity>(
        TEntity entity,
        CancellationToken cancellationToken = default)
        where TEntity : class;

    EntityEntry<TEntity> Update<TEntity>(TEntity entity)
        where TEntity : class;

    EntityEntry<TEntity> Remove<TEntity>(TEntity entity)
        where TEntity : class;

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    EntityEntry Entry(object entity);

    Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
