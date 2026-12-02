using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Module.Auth.Migrations
{
    /// <inheritdoc />
    public partial class AddProductStatsPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Register the new actions on the products feature so every role
            //    editor (current and future tenants) lists them.
            //    The catalog row is global, so a single conditional append covers all tenants.
            migrationBuilder.Sql(@"
                UPDATE ""Features""
                SET ""AvailableActions"" = ""AvailableActions"" || '[
                    {
                        ""Key"": ""stats"",
                        ""DisplayName"": ""Ver estadísticas"",
                        ""Description"": ""Permite ver el análisis de productos: rotación, ventas por talla y color, stock y artículos sin movimiento.""
                    },
                    {
                        ""Key"": ""cost"",
                        ""DisplayName"": ""Ver costos y márgenes"",
                        ""Description"": ""Permite ver el costo promedio, el precio de compra y el margen en el catálogo y las estadísticas.""
                    }
                ]'::jsonb
                WHERE ""Key"" = 'products'
                  AND NOT (""AvailableActions"" @> '[{""Key"": ""stats""}]'::jsonb);
            ");

            // 2. Product stats page access for every role that can already see
            //    all sellers' performance (Owner, Administrador, Supervisor).
            //    A role that only works the floor or the warehouse stays out.
            migrationBuilder.Sql(@"
                INSERT INTO ""AspNetRoleClaims"" (""RoleId"", ""ClaimType"", ""ClaimValue"")
                SELECT DISTINCT rc.""RoleId"", 'permission', 'products.stats'
                FROM ""AspNetRoleClaims"" rc
                WHERE rc.""ClaimType"" = 'permission'
                  AND rc.""ClaimValue"" = 'sales.readAll'
                  AND NOT EXISTS (
                      SELECT 1
                      FROM ""AspNetRoleClaims"" x
                      WHERE x.""RoleId"" = rc.""RoleId""
                        AND x.""ClaimType"" = 'permission'
                        AND x.""ClaimValue"" = 'products.stats');
            ");

            // 3. Cost/margin visibility for every role that can already edit the
            //    catalog (Owner, Administrador, Supervisor, Almacenero): anyone who
            //    manages prices and purchases keeps seeing costs; sales-floor roles
            //    (products:read only) stop seeing them.
            migrationBuilder.Sql(@"
                INSERT INTO ""AspNetRoleClaims"" (""RoleId"", ""ClaimType"", ""ClaimValue"")
                SELECT DISTINCT rc.""RoleId"", 'permission', 'products.cost'
                FROM ""AspNetRoleClaims"" rc
                WHERE rc.""ClaimType"" = 'permission'
                  AND rc.""ClaimValue"" = 'products.update'
                  AND NOT EXISTS (
                      SELECT 1
                      FROM ""AspNetRoleClaims"" x
                      WHERE x.""RoleId"" = rc.""RoleId""
                        AND x.""ClaimType"" = 'permission'
                        AND x.""ClaimValue"" = 'products.cost');
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                DELETE FROM ""AspNetRoleClaims""
                WHERE ""ClaimType"" = 'permission'
                  AND ""ClaimValue"" IN ('products.stats', 'products.cost');
            ");

            migrationBuilder.Sql(@"
                UPDATE ""Features"" f
                SET ""AvailableActions"" = s.actions
                FROM (
                    SELECT x.""Key"", jsonb_agg(elem) AS actions
                    FROM ""Features"" x
                         CROSS JOIN LATERAL jsonb_array_elements(x.""AvailableActions"") AS elem
                    WHERE x.""Key"" = 'products'
                      AND elem->>'Key' NOT IN ('stats', 'cost')
                    GROUP BY x.""Key""
                ) s
                WHERE f.""Key"" = s.""Key"";
            ");
        }
    }
}
