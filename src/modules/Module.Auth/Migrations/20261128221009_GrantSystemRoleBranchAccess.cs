using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Module.Auth.Migrations
{
    /// <inheritdoc />
    public partial class GrantSystemRoleBranchAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Data-only: users holding a system role (OWNER / ADMINISTRADOR)
            // had no UserBranchRole rows in the legacy model — the admin bypass
            // made branch memberships unnecessary. With the bypass gone they
            // need explicit access to every branch of their tenant.
            migrationBuilder.Sql(@"
                INSERT INTO ""UserBranches""
                    (""UserId"", ""BranchId"", ""TenantId"", ""CreatedAt"", ""CreatedBy"",
                     ""CreatedByName"", ""DeletedAt"", ""DeletedBy"", ""DeletedByName"")
                SELECT au.""Id"", b.""Id"", au.""TenantId"", NOW(), au.""Id"", 'platform',
                       NULL::timestamptz, NULL::uuid, NULL::text
                FROM ""AspNetUsers"" au
                JOIN ""AspNetRoles"" ar
                       ON ar.""Id"" = au.""RoleId""
                      AND ar.""NormalizedName"" IN ('OWNER', 'ADMINISTRADOR')
                JOIN ""Branches"" b ON b.""TenantId"" = au.""TenantId""
                ON CONFLICT (""UserId"", ""BranchId"") DO NOTHING;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Best effort: remove only the rows this migration created.
            migrationBuilder.Sql(@"
                DELETE FROM ""UserBranches"" ub
                WHERE ub.""CreatedByName"" = 'platform';");
        }
    }
}
