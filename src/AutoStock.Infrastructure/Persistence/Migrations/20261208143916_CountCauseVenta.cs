using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoStock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CountCauseVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_cycle_count_lines_cause",
                schema: "inventory",
                table: "cycle_count_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_adjustments_cause",
                schema: "inventory",
                table: "adjustments");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cycle_count_lines_cause",
                schema: "inventory",
                table: "cycle_count_lines",
                sql: "\"cause\" IN ('otra_ubicacion','danada','compra','devolucion','error_registro','robo','sin_identificar','baja','venta')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_adjustments_cause",
                schema: "inventory",
                table: "adjustments",
                sql: "\"cause\" IN ('otra_ubicacion','danada','compra','devolucion','error_registro','robo','sin_identificar','baja','venta')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_cycle_count_lines_cause",
                schema: "inventory",
                table: "cycle_count_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_adjustments_cause",
                schema: "inventory",
                table: "adjustments");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cycle_count_lines_cause",
                schema: "inventory",
                table: "cycle_count_lines",
                sql: "\"cause\" IN ('otra_ubicacion','danada','compra','devolucion','error_registro','robo','sin_identificar','baja')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_adjustments_cause",
                schema: "inventory",
                table: "adjustments",
                sql: "\"cause\" IN ('otra_ubicacion','danada','compra','devolucion','error_registro','robo','sin_identificar','baja')");
        }
    }
}
