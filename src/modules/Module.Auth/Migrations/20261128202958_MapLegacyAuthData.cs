using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Module.Auth.Migrations
{
    /// <inheritdoc />
    public partial class MapLegacyAuthData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Data-only migration: copies the legacy authorization model into the
            // new Identity tables. Purely additive — the legacy tables (Users,
            // Roles, UserBranchRoles, RoleFeaturePermissions) are NOT modified.
            // They are dropped later, after the cutover is verified.
            //
            // Password hashes are NOT copied: they come from Auth0 and cannot be
            // validated by ASP.NET Identity. Every user must set a new password on
            // first login (PasswordHash stays NULL).
            //
            // Login is email-based: UserName is filled with the email (Identity
            // convention for email-only systems).

            // 1. Roles: Id/Name preserved, NormalizedName derived.
            migrationBuilder.Sql(@"
                INSERT INTO ""AspNetRoles"" (""Id"", ""TenantId"", ""Name"", ""NormalizedName"", ""ConcurrencyStamp"")
                SELECT r.""Id"", r.""TenantId"", r.""Name"", UPPER(r.""Name""), gen_random_uuid()::text
                FROM ""Roles"" r
                WHERE r.""DeletedAt"" IS NULL;");

            // 2. System roles per tenant: Owner (not editable) and Administrador
            //    (the ex-TenantAdmin equivalent). Both carry the full permission set.
            migrationBuilder.Sql(@"
                INSERT INTO ""AspNetRoles"" (""Id"", ""TenantId"", ""Name"", ""NormalizedName"", ""ConcurrencyStamp"")
                SELECT gen_random_uuid(), t.""Id"", 'Owner', 'OWNER', gen_random_uuid()::text
                FROM ""Tenants"" t
                WHERE NOT EXISTS (
                    SELECT 1 FROM ""AspNetRoles"" r
                    WHERE r.""TenantId"" = t.""Id"" AND r.""NormalizedName"" = 'OWNER');");

            migrationBuilder.Sql(@"
                INSERT INTO ""AspNetRoles"" (""Id"", ""TenantId"", ""Name"", ""NormalizedName"", ""ConcurrencyStamp"")
                SELECT gen_random_uuid(), t.""Id"", 'Administrador', 'ADMINISTRADOR', gen_random_uuid()::text
                FROM ""Tenants"" t
                WHERE NOT EXISTS (
                    SELECT 1 FROM ""AspNetRoles"" r
                    WHERE r.""TenantId"" = t.""Id"" AND r.""NormalizedName"" = 'ADMINISTRADOR');");

            // 3. Permissions: one role claim per ""feature.action"" string,
            //    expanded from RoleFeaturePermissions (text[] column).
            migrationBuilder.Sql(@"
                INSERT INTO ""AspNetRoleClaims"" (""RoleId"", ""ClaimType"", ""ClaimValue"")
                SELECT DISTINCT rfp.""RoleId"", 'permission', rfp.""FeatureKey"" || '.' || a
                FROM ""RoleFeaturePermissions"" rfp
                CROSS JOIN LATERAL unnest(rfp.""Permissions"") AS a
                WHERE EXISTS (SELECT 1 FROM ""AspNetRoles"" ar WHERE ar.""Id"" = rfp.""RoleId"");");

            // 4. Full permission set for the system roles.
            migrationBuilder.Sql(@"
                INSERT INTO ""AspNetRoleClaims"" (""RoleId"", ""ClaimType"", ""ClaimValue"")
                SELECT r.""Id"", 'permission', a
                FROM ""AspNetRoles"" r
                CROSS JOIN LATERAL unnest(ARRAY[
                    'products.read', 'products.create', 'products.update', 'products.delete',
                    'transfers.read', 'transfers.create', 'transfers.update', 'transfers.delete',
                    'receptions.read', 'receptions.create', 'receptions.update', 'receptions.delete',
                    'pos.read', 'pos.create', 'pos.update', 'pos.delete',
                    'sales.read', 'sales.readAll', 'sales.margin',
                    'closures.read', 'closures.create', 'closures.update',
                    'users.read', 'users.create', 'users.update', 'users.password_reset',
                    'roles.read', 'roles.manage',
                    'branches.read', 'branches.create', 'branches.update',
                    'tenants.plan'
                ]) AS a
                WHERE r.""NormalizedName"" IN ('OWNER', 'ADMINISTRADOR');");

            // 5. Users: only the fields the new flow needs. RoleId is resolved
            //    by legacy type — CASE on u."Type", never COALESCE (every tenant
            //    has an OWNER row, so a COALESCE over the Owner join would match
            //    first and hand every user full permissions):
            //      Type=2 (Owner)       -> system Owner role
            //      Type=1 (TenantAdmin) -> system Administrador role
            //      otherwise            -> the most recent branch membership's role
            //    The column is NOT NULL: a user with no role at all fails loudly
            //    here instead of leaving nulls behind.
            migrationBuilder.Sql(@"
                INSERT INTO ""AspNetUsers""
                    (""Id"", ""TenantId"", ""Status"", ""IsTenantOwner"", ""RoleId"",
                     ""CreatedAt"", ""CreatedBy"", ""CreatedByName"",
                     ""UserName"", ""NormalizedUserName"", ""Email"", ""NormalizedEmail"",
                     ""EmailConfirmed"", ""PasswordHash"", ""SecurityStamp"",
                     ""ConcurrencyStamp"", ""PhoneNumber"", ""PhoneNumberConfirmed"",
                     ""TwoFactorEnabled"", ""LockoutEnd"", ""LockoutEnabled"",
                     ""AccessFailedCount"")
                SELECT u.""Id"", u.""TenantId"", u.""Status"", (u.""Type"" = 2),
                       CASE u.""Type""
                           WHEN 2 THEN own_r.""Id""
                           WHEN 1 THEN adm_r.""Id""
                           ELSE (SELECT ubr.""RoleId""
                                 FROM ""UserBranchRoles"" ubr
                                 JOIN ""AspNetRoles"" ar ON ar.""Id"" = ubr.""RoleId""
                                 WHERE ubr.""UserId"" = u.""Id"" AND ubr.""DeletedAt"" IS NULL
                                 ORDER BY ubr.""CreatedAt"" DESC
                                 LIMIT 1)
                       END,
                       u.""CreatedAt"", u.""CreatedBy"", u.""CreatedByName"",
                       u.""Email"", UPPER(u.""Email""), u.""Email"", UPPER(u.""Email""),
                       TRUE, NULL, gen_random_uuid()::text,
                       gen_random_uuid()::text, NULL, FALSE,
                       FALSE, NULL, TRUE,
                       0
                FROM ""Users"" u
                LEFT JOIN ""AspNetRoles"" own_r
                       ON own_r.""TenantId"" = u.""TenantId"" AND own_r.""NormalizedName"" = 'OWNER'
                LEFT JOIN ""AspNetRoles"" adm_r
                       ON adm_r.""TenantId"" = u.""TenantId"" AND adm_r.""NormalizedName"" = 'ADMINISTRADOR'
                WHERE u.""DeletedAt"" IS NULL;");

            // 6. Branch access: one row per (user, branch), independent of role.
            migrationBuilder.Sql(@"
                INSERT INTO ""UserBranches""
                    (""UserId"", ""BranchId"", ""TenantId"", ""CreatedAt"", ""CreatedBy"",
                     ""CreatedByName"", ""DeletedAt"", ""DeletedBy"", ""DeletedByName"")
                SELECT DISTINCT ubr.""UserId"", ubr.""BranchId"", ubr.""TenantId"",
                       ubr.""CreatedAt"", ubr.""CreatedBy"", ubr.""CreatedByName"",
                       NULL::timestamptz, NULL::uuid, NULL::text
                FROM ""UserBranchRoles"" ubr
                JOIN ""AspNetUsers"" au ON au.""Id"" = ubr.""UserId""
                JOIN ""Branches"" b ON b.""Id"" = ubr.""BranchId""
                WHERE ubr.""DeletedAt"" IS NULL
                ON CONFLICT (""UserId"", ""BranchId"") DO NOTHING;");

            // 7. Backfill guard: fail the migration (and roll everything back)
            //    if any non-owner user ended up with the OWNER role — that would
            //    mean the CASE above regressed and permissions leaked.
            migrationBuilder.Sql(@"
                DO $$
                DECLARE offending int;
                BEGIN
                    SELECT COUNT(*) INTO offending
                    FROM ""AspNetUsers"" u
                    JOIN ""AspNetRoles"" r ON r.""Id"" = u.""RoleId""
                    WHERE r.""NormalizedName"" = 'OWNER'
                      AND NOT u.""IsTenantOwner"";

                    IF offending > 0 THEN
                        RAISE EXCEPTION
                            'Backfill guard failed: % user(s) without IsTenantOwner got the OWNER role',
                            offending;
                    END IF;
                END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Best effort: remove the migrated data, leaving the legacy tables
            // (source of truth until the cutover) untouched.
            migrationBuilder.Sql(@"DELETE FROM ""UserBranches"";");
            migrationBuilder.Sql(@"DELETE FROM ""AspNetUsers"";");
            migrationBuilder.Sql(@"DELETE FROM ""AspNetRoleClaims"";");
            migrationBuilder.Sql(@"DELETE FROM ""AspNetRoles"";");
        }

    }
}
