using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoStock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CategoriaOemOpcional : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "oem_optional",
                schema: "catalog",
                table: "categories",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Refrigerantes y aditivos no llevan código OEM: la categoría de fábrica "quimicos" lo marca
            // y sus repuestos sin OEM dejan de quedar pendientes
            migrationBuilder.Sql("UPDATE catalog.categories SET oem_optional = true WHERE id = 'quimicos';");
            migrationBuilder.Sql(@"UPDATE catalog.products p SET oem_pending = false
                WHERE p.category_id = 'quimicos' AND p.oem_pending
                  AND NOT EXISTS (SELECT 1 FROM catalog.product_codes c WHERE c.product_id = p.id AND c.kind IN ('oem_principal', 'oem_adicional'));");

            // Guardar una ficha repetía su OEM principal como "adicional": se quitan esas copias
            migrationBuilder.Sql(@"DELETE FROM catalog.product_codes a USING catalog.product_codes b
                WHERE a.product_id = b.product_id AND a.code_norm = b.code_norm
                  AND a.kind = 'oem_adicional' AND b.kind = 'oem_principal';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "oem_optional",
                schema: "catalog",
                table: "categories");
        }
    }
}
