using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoStock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BodegasYSubdivisiones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_zones_code",
                schema: "config",
                table: "zones");

            migrationBuilder.AlterColumn<string>(
                name: "code",
                schema: "config",
                table: "zones",
                type: "character varying(4)",
                maxLength: 4,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                schema: "config",
                table: "zones",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "levels",
                schema: "config",
                table: "shelves",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // Las zonas de siempre pasan a ser bodegas: el código queda en mayúscula (A, B, C)
            // y su tipo es la misma letra.
            migrationBuilder.Sql("UPDATE config.zones SET kind = lower(code), code = upper(code);");

            // Las estanterías que ya tienen mercancía en subdivisiones altas quedan con esas subdivisiones.
            migrationBuilder.Sql("""
                UPDATE config.shelves s SET levels = LEAST(30, GREATEST(s.levels, m.lv))
                FROM (
                    SELECT tenant_id, split_part(code, '-', 1) || '-' || split_part(code, '-', 2) AS shelf, max(split_part(code, '-', 3)::int) AS lv
                    FROM (
                        SELECT tenant_id, code FROM inventory.lot_places
                        UNION ALL
                        SELECT tenant_id, location FROM catalog.products WHERE location IS NOT NULL
                    ) x
                    WHERE code ~ '^[ABC][0-9]{0,2}-[0-9]{2}-[0-9]{1,2}$'
                    GROUP BY 1, 2
                ) m
                WHERE s.tenant_id = m.tenant_id AND s.code = m.shelf;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_zones_kind",
                schema: "config",
                table: "zones",
                sql: "\"kind\" IN ('a','b','c')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_zones_kind",
                schema: "config",
                table: "zones");

            migrationBuilder.Sql("DELETE FROM config.zones WHERE length(code) > 1; UPDATE config.zones SET code = lower(code);");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "config",
                table: "zones");

            migrationBuilder.DropColumn(
                name: "levels",
                schema: "config",
                table: "shelves");

            migrationBuilder.AlterColumn<string>(
                name: "code",
                schema: "config",
                table: "zones",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(4)",
                oldMaxLength: 4);

            migrationBuilder.AddCheckConstraint(
                name: "ck_zones_code",
                schema: "config",
                table: "zones",
                sql: "\"code\" IN ('a','b','c')");
        }
    }
}
