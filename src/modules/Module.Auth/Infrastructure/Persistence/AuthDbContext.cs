using Common.Contracts.authentication;
using Common.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Infrastructure.Persistence;

// New authentication stack: ASP.NET Core Identity tables (AspNetUsers, AspNetRoles,
// claims, logins, tokens) plus the new UserBranch table. The legacy entities
// (User, Role, UserBranchRole, RoleFeaturePermission) stay mapped until the
// cutover migration drops them: their physical tables keep the old names via
// ToTable, only the DbSet properties changed (LegacyUsers/LegacyRoles) because
// IdentityDbContext already declares Users/Roles.
public class AuthDbContext(DbContextOptions<AuthDbContext> options, ITenantConnectionContext tenantConnectionContext)
    : IdentityDbContext<AuthUser, AuthRole, Guid>(options), IAuthDbContext
{
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var tenantEntries = ChangeTracker.Entries<IMustHaveTenant>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .ToList();

        if (tenantEntries.Count != 0)
        {
            var currentTenantId = tenantConnectionContext.TenantId;

            foreach (var entry in tenantEntries)
            {
                if (entry.State == EntityState.Added && currentTenantId.HasValue)
                    entry.Entity.TenantId = currentTenantId.Value;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }

    // ── Legacy model (tables keep their original names) ──────────────
    public DbSet<Tenant> Tenants { get; set; }
    public DbSet<Plan> Plans { get; set; }
    public DbSet<Feature> Features { get; set; }
    public DbSet<User> LegacyUsers { get; set; }
    public DbSet<Role> LegacyRoles { get; set; }
    public DbSet<Branch> Branches { get; set; }
    public DbSet<UserBranchRole> UserBranchRoles { get; set; }
    public DbSet<TenantDataBase> TenantDatabases { get; set; }
    public DbSet<RoleFeaturePermission> RoleFeaturePermissions { get; set; }

    // ── New model ────────────────────────────────────────────────────
    public DbSet<UserBranch> UserBranches { get; set; }

    // IAuthDbContext keeps the original member names so use cases and
    // seeders are untouched by the DbSet rename above.
    DbSet<User> IAuthDbContext.Users => LegacyUsers;
    DbSet<Role> IAuthDbContext.Roles => LegacyRoles;
    DbSet<AuthUser> IAuthDbContext.AuthUsers => Users;
    DbSet<AuthRole> IAuthDbContext.AuthRoles => Roles;
    DbSet<IdentityRoleClaim<Guid>> IAuthDbContext.RoleClaims => RoleClaims;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Every decimal column is stored as numeric(18,4). PostgreSQL rounds on write,
        // so values can never exceed the precision .NET decimal can read back.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.HasIndex(u => u.Email).IsUnique();

            e.HasMany(u => u.UserBranchRoles)
                .WithOne(ubr => ubr.User)
                .HasForeignKey(ubr => ubr.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            e.Ignore(u => u.Tenant);

            e.HasQueryFilter(u => u.DeletedAt == null && u.TenantId == tenantConnectionContext.TenantId);
        });

        modelBuilder.Entity<Role>(e =>
        {
            e.ToTable("Roles");
            e.HasIndex(r => new { r.TenantId, r.Name }).IsUnique();

            e.HasMany(r => r.RoleFeaturePermissions)
                .WithOne(rfp => rfp.Role)
                .HasForeignKey(rfp => rfp.RoleId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasQueryFilter(r => r.TenantId == tenantConnectionContext.TenantId);
        });

        modelBuilder.Entity<Tenant>(e =>
        {
            e.HasOne(t => t.OwnerUser)
                .WithMany()
                .HasForeignKey(t => t.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(t => t.TenantDataBase)
                .WithMany(d => d.Tenants)
                .HasForeignKey(t => t.DataBaseId);

            e.HasOne(t => t.Plan)
                .WithMany()
                .HasForeignKey(t => t.PlanId);

            e.HasMany(t => t.Branches)
                .WithOne(b => b.Tenant)
                .HasForeignKey(b => b.TenantId);
        });

        modelBuilder.Entity<Plan>(e =>
        {
            e.OwnsMany(p => p.DefaultRolesTemplate, builder =>
            {
                builder.ToJson();
                builder.OwnsMany(r => r.Permissions);
            });

            e.OwnsOne(p => p.DefaultCatalogTemplate, builder =>
            {
                builder.ToJson();
                builder.OwnsMany(t => t.Sizes);
                builder.OwnsMany(t => t.Brands);
                builder.OwnsMany(t => t.Categories);
            });
        });

        modelBuilder.Entity<Feature>(e =>
        {
            e.HasKey(f => f.Key);
            e.Property(f => f.Key).HasMaxLength(100);

            e.OwnsMany(f => f.AvailableActions, builder =>
            {
                builder.ToJson();
            });
        });

        modelBuilder.Entity<RoleFeaturePermission>(e =>
        {
            e.HasIndex(rfp => new { rfp.RoleId, rfp.FeatureKey }).IsUnique();

            e.HasOne(rfp => rfp.Feature)
                .WithMany(f => f.RoleFeaturePermissions)
                .HasForeignKey(rfp => rfp.FeatureKey)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(rfp => rfp.TenantId == tenantConnectionContext.TenantId);
        });

        modelBuilder.Entity<UserBranchRole>(ubr =>
        {
            ubr.HasKey(ur => new { ur.UserId, ur.BranchId, ur.RoleId });

            ubr.HasOne(ur => ur.Branch)
                .WithMany(b => b.UserBranchRoles)
                .HasForeignKey(ur => ur.BranchId);

            ubr.HasOne(ur => ur.Role)
                .WithMany(r => r.UserRoles)
                .HasForeignKey(ur => ur.RoleId);

            ubr.HasQueryFilter(ur => ur.TenantId == tenantConnectionContext.TenantId);
        });

        modelBuilder.Entity<Branch>(e =>
        {
            e.HasQueryFilter(branch => branch.TenantId == tenantConnectionContext.TenantId);
        });

        // ── New model ──────────────────────────────────────────────
        // IdentityDbContext already configured the AspNet* tables (names,
        // lengths, normalized indexes). Only the tenant pieces are ours.
        //
        // FK policy: TenantId is a routing discriminator (query filters), never
        // an FK — matching the legacy Users/Roles and the tenant-schema tables,
        // where no Tenants table is reachable at all. Intra-model relationships
        // (UserBranch -> Branch/AuthUser, AuthUser -> AuthRole) keep real FKs.

        modelBuilder.Entity<AuthUser>(e =>
        {
            e.HasIndex(u => u.TenantId);

            e.HasOne(u => u.Role)
                .WithMany()
                .HasForeignKey(u => u.RoleId)
                .OnDelete(DeleteBehavior.Restrict);

            // When no tenant is resolved yet (login, password setup), users of
            // every tenant are visible — that is the whole point of the flow.
            // Every post-authentication query keeps the tenant filter.
            e.HasQueryFilter(u =>
                tenantConnectionContext.TenantId == null ||
                u.TenantId == tenantConnectionContext.TenantId);
        });

        modelBuilder.Entity<AuthRole>(e =>
        {
            // Identity's default RoleNameIndex is globally unique on
            // NormalizedName; multi-tenant roles repeat names across tenants
            // (Vendedor, OWNER, ADMINISTRADOR...). Uniqueness is enforced by
            // (TenantId, Name) below instead.
            e.HasIndex(r => r.NormalizedName).IsUnique(false);

            e.HasIndex(r => r.TenantId);
            e.HasIndex(r => new { r.TenantId, r.Name }).IsUnique();
            e.HasQueryFilter(r => r.TenantId == tenantConnectionContext.TenantId);
        });

        // One claim per (role, type, value) — re-runs or double inserts fail
        // loudly instead of duplicating permissions.
        modelBuilder.Entity<IdentityRoleClaim<Guid>>(e =>
        {
            e.HasIndex(rc => new { rc.RoleId, rc.ClaimType, rc.ClaimValue }).IsUnique();
        });

        modelBuilder.Entity<UserBranch>(e =>
        {
            e.HasKey(ub => new { ub.UserId, ub.BranchId });

            e.HasIndex(ub => ub.TenantId);

            e.HasOne(ub => ub.User)
                .WithMany()
                .HasForeignKey(ub => ub.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(ub => ub.Branch)
                .WithMany()
                .HasForeignKey(ub => ub.BranchId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(ub => ub.TenantId == tenantConnectionContext.TenantId);
        });
    }
}
