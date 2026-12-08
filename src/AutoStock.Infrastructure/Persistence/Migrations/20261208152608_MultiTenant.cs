using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoStock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MultiTenant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_products_categories_category_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "fk_products_sale_units_sale_unit",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "fk_products_subcategories_subcategory_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "fk_subcategories_categories_category_id",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropPrimaryKey(
                name: "pk_zones",
                schema: "config",
                table: "zones");

            migrationBuilder.DropIndex(
                name: "ix_suppliers_code",
                schema: "purchasing",
                table: "suppliers");

            migrationBuilder.DropIndex(
                name: "ix_supplier_claims_number",
                schema: "returns",
                table: "supplier_claims");

            migrationBuilder.DropPrimaryKey(
                name: "pk_subcategories",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropIndex(
                name: "ix_subcategories_category_id",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropIndex(
                name: "ix_stock_units_code",
                schema: "inventory",
                table: "stock_units");

            migrationBuilder.DropIndex(
                name: "ix_special_orders_number",
                schema: "sales",
                table: "special_orders");

            migrationBuilder.DropPrimaryKey(
                name: "pk_shelves",
                schema: "config",
                table: "shelves");

            migrationBuilder.DropIndex(
                name: "ix_sessions_number",
                schema: "cash",
                table: "sessions");

            migrationBuilder.DropIndex(
                name: "ux_sessions_one_open",
                schema: "cash",
                table: "sessions");

            migrationBuilder.DropPrimaryKey(
                name: "pk_sequences",
                schema: "config",
                table: "sequences");

            migrationBuilder.DropPrimaryKey(
                name: "pk_sale_units",
                schema: "catalog",
                table: "sale_units");

            migrationBuilder.DropPrimaryKey(
                name: "pk_rules",
                schema: "config",
                table: "rules");

            migrationBuilder.DropIndex(
                name: "ix_returns_number",
                schema: "returns",
                table: "returns");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_number",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_products_key",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_products_sale_unit",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_products_subcategory_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_product_codes_product_id_code_norm_kind_supplier_id",
                schema: "catalog",
                table: "product_codes");

            migrationBuilder.DropIndex(
                name: "ix_part_requests_number",
                schema: "workshop",
                table: "part_requests");

            migrationBuilder.DropIndex(
                name: "ix_moves_number",
                schema: "cash",
                table: "moves");

            migrationBuilder.DropIndex(
                name: "ix_lots_number",
                schema: "inventory",
                table: "lots");

            migrationBuilder.DropIndex(
                name: "ix_lost_demand_query_norm",
                schema: "catalog",
                table: "lost_demand");

            migrationBuilder.DropIndex(
                name: "ix_lines_document_id_line_no",
                schema: "sales",
                table: "lines");

            migrationBuilder.DropIndex(
                name: "ix_invoices_number",
                schema: "sales",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "ix_invoices_token",
                schema: "sales",
                table: "invoices");

            migrationBuilder.DropPrimaryKey(
                name: "pk_inbox",
                schema: "integration",
                table: "inbox");

            migrationBuilder.DropPrimaryKey(
                name: "pk_idempotency",
                schema: "integration",
                table: "idempotency");

            migrationBuilder.DropIndex(
                name: "ix_expenses_number",
                schema: "cash",
                table: "expenses");

            migrationBuilder.DropIndex(
                name: "ix_documents_quote_number",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropIndex(
                name: "ix_documents_sale_number",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropIndex(
                name: "ix_documents_share_token",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropIndex(
                name: "ix_cycle_counts_number",
                schema: "inventory",
                table: "cycle_counts");

            migrationBuilder.DropIndex(
                name: "ix_cycle_counts_shelf",
                schema: "inventory",
                table: "cycle_counts");

            migrationBuilder.DropIndex(
                name: "ix_cycle_count_lines_count_id_index",
                schema: "inventory",
                table: "cycle_count_lines");

            migrationBuilder.DropIndex(
                name: "ix_credit_notes_number",
                schema: "returns",
                table: "credit_notes");

            migrationBuilder.DropIndex(
                name: "ix_clients_autoclient_id",
                schema: "clients",
                table: "clients");

            migrationBuilder.DropIndex(
                name: "ix_clients_code",
                schema: "clients",
                table: "clients");

            migrationBuilder.DropPrimaryKey(
                name: "pk_categories",
                schema: "catalog",
                table: "categories");

            migrationBuilder.DropPrimaryKey(
                name: "pk_business",
                schema: "config",
                table: "business");

            migrationBuilder.DropPrimaryKey(
                name: "pk_billing",
                schema: "config",
                table: "billing");

            migrationBuilder.DropIndex(
                name: "ix_adjustments_number",
                schema: "inventory",
                table: "adjustments");

            migrationBuilder.EnsureSchema(
                name: "platform");

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "config",
                table: "zones",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "identity",
                table: "users",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "unit_events",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "purchasing",
                table: "suppliers",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "returns",
                table: "supplier_claims",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "catalog",
                table: "subcategories",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "stock_units",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "stock_movements",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "sales",
                table: "special_orders",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "sales",
                table: "special_order_payments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "config",
                table: "shelves",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "cash",
                table: "sessions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "config",
                table: "sequences",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "catalog",
                table: "sale_units",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "config",
                table: "rules",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "returns",
                table: "returns",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "reservations",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "approvals",
                table: "requests",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "purchasing",
                table: "purchase_orders",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "purchasing",
                table: "purchase_lines",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "catalog",
                table: "products",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "catalog",
                table: "product_suppliers",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "catalog",
                table: "product_codes",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "sales",
                table: "payments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "workshop",
                table: "part_requests",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "integration",
                table: "outbox",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "cash",
                table: "moves",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "lots",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "lot_places",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "catalog",
                table: "lost_demand",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "sales",
                table: "lines",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "sales",
                table: "invoices",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "integration",
                table: "inbox",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "integration",
                table: "idempotency",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "cash",
                table: "expenses",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "audit",
                table: "entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "sales",
                table: "documents",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "sales",
                table: "document_views",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "sales",
                table: "document_sends",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "cycle_counts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "cycle_count_lines",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "returns",
                table: "credit_notes",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "catalog",
                table: "compatibilities",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "clients",
                table: "clients",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "catalog",
                table: "categories",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "config",
                table: "business",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "config",
                table: "billing",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "inventory",
                table: "adjustments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddPrimaryKey(
                name: "pk_zones",
                schema: "config",
                table: "zones",
                columns: new[] { "tenant_id", "code" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_subcategories",
                schema: "catalog",
                table: "subcategories",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_shelves",
                schema: "config",
                table: "shelves",
                columns: new[] { "tenant_id", "code" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_sequences",
                schema: "config",
                table: "sequences",
                columns: new[] { "tenant_id", "name" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_sale_units",
                schema: "catalog",
                table: "sale_units",
                columns: new[] { "tenant_id", "name" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_rules",
                schema: "config",
                table: "rules",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_inbox",
                schema: "integration",
                table: "inbox",
                columns: new[] { "tenant_id", "message_id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_idempotency",
                schema: "integration",
                table: "idempotency",
                columns: new[] { "tenant_id", "key" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_categories",
                schema: "catalog",
                table: "categories",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_business",
                schema: "config",
                table: "business",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_billing",
                schema: "config",
                table: "billing",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateTable(
                name: "tenants",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenants", x => x.id);
                    table.CheckConstraint("ck_tenants_status", "\"status\" IN ('activo','suspendido')");
                });

            // Los datos que ya existían son del local principal (Tenant.DefaultId)
            migrationBuilder.Sql("""
                INSERT INTO platform.tenants (id, name, status, created_at)
                SELECT '00000000-0000-0000-0000-000000000001',
                       COALESCE((SELECT trade_name FROM config.business LIMIT 1), 'Mi autorepuesto'), 'activo', now();
                UPDATE audit.entries SET tenant_id = '00000000-0000-0000-0000-000000000001' WHERE tenant_id IS NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_zones_tenant_id",
                schema: "config",
                table: "zones",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_tenant_id",
                schema: "identity",
                table: "users",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_unit_events_tenant_id",
                schema: "inventory",
                table: "unit_events",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_code",
                schema: "purchasing",
                table: "suppliers",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_tenant_id",
                schema: "purchasing",
                table: "suppliers",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_claims_number",
                schema: "returns",
                table: "supplier_claims",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_supplier_claims_tenant_id",
                schema: "returns",
                table: "supplier_claims",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_subcategories_tenant_id",
                schema: "catalog",
                table: "subcategories",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_subcategories_tenant_id_category_id",
                schema: "catalog",
                table: "subcategories",
                columns: new[] { "tenant_id", "category_id" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_units_code",
                schema: "inventory",
                table: "stock_units",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_units_tenant_id",
                schema: "inventory",
                table: "stock_units",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id",
                schema: "inventory",
                table: "stock_movements",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_special_orders_number",
                schema: "sales",
                table: "special_orders",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_special_orders_tenant_id",
                schema: "sales",
                table: "special_orders",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_special_order_payments_tenant_id",
                schema: "sales",
                table: "special_order_payments",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_shelves_tenant_id",
                schema: "config",
                table: "shelves",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_sessions_number",
                schema: "cash",
                table: "sessions",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sessions_tenant_id",
                schema: "cash",
                table: "sessions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ux_sessions_one_open",
                schema: "cash",
                table: "sessions",
                columns: new[] { "tenant_id", "status" },
                unique: true,
                filter: "status = 'abierta'");

            migrationBuilder.CreateIndex(
                name: "ix_sequences_tenant_id",
                schema: "config",
                table: "sequences",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_sale_units_tenant_id",
                schema: "catalog",
                table: "sale_units",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_rules_tenant_id",
                schema: "config",
                table: "rules",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_returns_number",
                schema: "returns",
                table: "returns",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_returns_tenant_id",
                schema: "returns",
                table: "returns",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_tenant_id",
                schema: "inventory",
                table: "reservations",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_requests_tenant_id",
                schema: "approvals",
                table: "requests",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_number",
                schema: "purchasing",
                table: "purchase_orders",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_tenant_id",
                schema: "purchasing",
                table: "purchase_orders",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_lines_tenant_id",
                schema: "purchasing",
                table: "purchase_lines",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_key",
                schema: "catalog",
                table: "products",
                columns: new[] { "tenant_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id",
                schema: "catalog",
                table: "products",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id_category_id",
                schema: "catalog",
                table: "products",
                columns: new[] { "tenant_id", "category_id" });

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id_sale_unit",
                schema: "catalog",
                table: "products",
                columns: new[] { "tenant_id", "sale_unit" });

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id_subcategory_id",
                schema: "catalog",
                table: "products",
                columns: new[] { "tenant_id", "subcategory_id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_suppliers_tenant_id",
                schema: "catalog",
                table: "product_suppliers",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_codes_product_id",
                schema: "catalog",
                table: "product_codes",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_codes_product_id_code_norm_kind_supplier_id",
                schema: "catalog",
                table: "product_codes",
                columns: new[] { "tenant_id", "product_id", "code_norm", "kind", "supplier_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_product_codes_tenant_id",
                schema: "catalog",
                table: "product_codes",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_payments_tenant_id",
                schema: "sales",
                table: "payments",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_part_requests_number",
                schema: "workshop",
                table: "part_requests",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_part_requests_tenant_id",
                schema: "workshop",
                table: "part_requests",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_tenant_id",
                schema: "integration",
                table: "outbox",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_moves_number",
                schema: "cash",
                table: "moves",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_moves_tenant_id",
                schema: "cash",
                table: "moves",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lots_number",
                schema: "inventory",
                table: "lots",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lots_tenant_id",
                schema: "inventory",
                table: "lots",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lot_places_tenant_id",
                schema: "inventory",
                table: "lot_places",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lost_demand_query_norm",
                schema: "catalog",
                table: "lost_demand",
                columns: new[] { "tenant_id", "query_norm" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lost_demand_tenant_id",
                schema: "catalog",
                table: "lost_demand",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lines_document_id",
                schema: "sales",
                table: "lines",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_lines_document_id_line_no",
                schema: "sales",
                table: "lines",
                columns: new[] { "tenant_id", "document_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lines_tenant_id",
                schema: "sales",
                table: "lines",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_number",
                schema: "sales",
                table: "invoices",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id",
                schema: "sales",
                table: "invoices",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_token",
                schema: "sales",
                table: "invoices",
                columns: new[] { "tenant_id", "token" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inbox_tenant_id",
                schema: "integration",
                table: "inbox",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_tenant_id",
                schema: "integration",
                table: "idempotency",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_number",
                schema: "cash",
                table: "expenses",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_expenses_tenant_id",
                schema: "cash",
                table: "expenses",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_entries_tenant_id",
                schema: "audit",
                table: "entries",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_documents_quote_number",
                schema: "sales",
                table: "documents",
                columns: new[] { "tenant_id", "quote_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_documents_sale_number",
                schema: "sales",
                table: "documents",
                columns: new[] { "tenant_id", "sale_number" },
                unique: true,
                filter: "sale_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_documents_share_token",
                schema: "sales",
                table: "documents",
                columns: new[] { "tenant_id", "share_token" },
                unique: true,
                filter: "share_token IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_documents_tenant_id",
                schema: "sales",
                table: "documents",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_document_views_tenant_id",
                schema: "sales",
                table: "document_views",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_document_sends_tenant_id",
                schema: "sales",
                table: "document_sends",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_counts_number",
                schema: "inventory",
                table: "cycle_counts",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cycle_counts_shelf",
                schema: "inventory",
                table: "cycle_counts",
                columns: new[] { "tenant_id", "shelf" },
                unique: true,
                filter: "status = 'en_curso'");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_counts_tenant_id",
                schema: "inventory",
                table: "cycle_counts",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_count_lines_count_id",
                schema: "inventory",
                table: "cycle_count_lines",
                column: "count_id");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_count_lines_count_id_index",
                schema: "inventory",
                table: "cycle_count_lines",
                columns: new[] { "tenant_id", "count_id", "index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cycle_count_lines_tenant_id",
                schema: "inventory",
                table: "cycle_count_lines",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_number",
                schema: "returns",
                table: "credit_notes",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_tenant_id",
                schema: "returns",
                table: "credit_notes",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_compatibilities_tenant_id",
                schema: "catalog",
                table: "compatibilities",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_clients_autoclient_id",
                schema: "clients",
                table: "clients",
                columns: new[] { "tenant_id", "autoclient_id" },
                unique: true,
                filter: "autoclient_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_clients_code",
                schema: "clients",
                table: "clients",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clients_tenant_id",
                schema: "clients",
                table: "clients",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_categories_tenant_id",
                schema: "catalog",
                table: "categories",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_business_tenant_id",
                schema: "config",
                table: "business",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_tenant_id",
                schema: "config",
                table: "billing",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_adjustments_number",
                schema: "inventory",
                table: "adjustments",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_adjustments_tenant_id",
                schema: "inventory",
                table: "adjustments",
                column: "tenant_id");

            migrationBuilder.AddForeignKey(
                name: "fk_adjustments_tenants_tenant_id",
                schema: "inventory",
                table: "adjustments",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_billing_tenants_tenant_id",
                schema: "config",
                table: "billing",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_business_tenants_tenant_id",
                schema: "config",
                table: "business",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_categories_tenants_tenant_id",
                schema: "catalog",
                table: "categories",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_clients_tenants_tenant_id",
                schema: "clients",
                table: "clients",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_compatibilities_tenants_tenant_id",
                schema: "catalog",
                table: "compatibilities",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_credit_notes_tenants_tenant_id",
                schema: "returns",
                table: "credit_notes",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_cycle_count_lines_tenants_tenant_id",
                schema: "inventory",
                table: "cycle_count_lines",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_cycle_counts_tenants_tenant_id",
                schema: "inventory",
                table: "cycle_counts",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_document_sends_tenants_tenant_id",
                schema: "sales",
                table: "document_sends",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_document_views_tenants_tenant_id",
                schema: "sales",
                table: "document_views",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_documents_tenants_tenant_id",
                schema: "sales",
                table: "documents",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_entries_tenants_tenant_id",
                schema: "audit",
                table: "entries",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_expenses_tenants_tenant_id",
                schema: "cash",
                table: "expenses",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_idempotency_tenants_tenant_id",
                schema: "integration",
                table: "idempotency",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_inbox_tenants_tenant_id",
                schema: "integration",
                table: "inbox",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_invoices_tenants_tenant_id",
                schema: "sales",
                table: "invoices",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lines_tenants_tenant_id",
                schema: "sales",
                table: "lines",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lost_demand_tenants_tenant_id",
                schema: "catalog",
                table: "lost_demand",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lot_places_tenants_tenant_id",
                schema: "inventory",
                table: "lot_places",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lots_tenants_tenant_id",
                schema: "inventory",
                table: "lots",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_moves_tenants_tenant_id",
                schema: "cash",
                table: "moves",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_outbox_tenants_tenant_id",
                schema: "integration",
                table: "outbox",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_part_requests_tenants_tenant_id",
                schema: "workshop",
                table: "part_requests",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_payments_tenants_tenant_id",
                schema: "sales",
                table: "payments",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_product_codes_tenants_tenant_id",
                schema: "catalog",
                table: "product_codes",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_product_suppliers_tenants_tenant_id",
                schema: "catalog",
                table: "product_suppliers",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_products_categories_tenant_id_category_id",
                schema: "catalog",
                table: "products",
                columns: new[] { "tenant_id", "category_id" },
                principalSchema: "catalog",
                principalTable: "categories",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_products_sale_units_tenant_id_sale_unit",
                schema: "catalog",
                table: "products",
                columns: new[] { "tenant_id", "sale_unit" },
                principalSchema: "catalog",
                principalTable: "sale_units",
                principalColumns: new[] { "tenant_id", "name" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_products_subcategories_tenant_id_subcategory_id",
                schema: "catalog",
                table: "products",
                columns: new[] { "tenant_id", "subcategory_id" },
                principalSchema: "catalog",
                principalTable: "subcategories",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_products_tenants_tenant_id",
                schema: "catalog",
                table: "products",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_purchase_lines_tenants_tenant_id",
                schema: "purchasing",
                table: "purchase_lines",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_purchase_orders_tenants_tenant_id",
                schema: "purchasing",
                table: "purchase_orders",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_requests_tenants_tenant_id",
                schema: "approvals",
                table: "requests",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_reservations_tenants_tenant_id",
                schema: "inventory",
                table: "reservations",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_returns_tenants_tenant_id",
                schema: "returns",
                table: "returns",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_rules_tenants_tenant_id",
                schema: "config",
                table: "rules",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sale_units_tenants_tenant_id",
                schema: "catalog",
                table: "sale_units",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sequences_tenants_tenant_id",
                schema: "config",
                table: "sequences",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sessions_tenants_tenant_id",
                schema: "cash",
                table: "sessions",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_shelves_tenants_tenant_id",
                schema: "config",
                table: "shelves",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_special_order_payments_tenants_tenant_id",
                schema: "sales",
                table: "special_order_payments",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_special_orders_tenants_tenant_id",
                schema: "sales",
                table: "special_orders",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_movements_tenants_tenant_id",
                schema: "inventory",
                table: "stock_movements",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_units_tenants_tenant_id",
                schema: "inventory",
                table: "stock_units",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_subcategories_categories_tenant_id_category_id",
                schema: "catalog",
                table: "subcategories",
                columns: new[] { "tenant_id", "category_id" },
                principalSchema: "catalog",
                principalTable: "categories",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_subcategories_tenants_tenant_id",
                schema: "catalog",
                table: "subcategories",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_supplier_claims_tenants_tenant_id",
                schema: "returns",
                table: "supplier_claims",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_suppliers_tenants_tenant_id",
                schema: "purchasing",
                table: "suppliers",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_unit_events_tenants_tenant_id",
                schema: "inventory",
                table: "unit_events",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_users_tenants_tenant_id",
                schema: "identity",
                table: "users",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_zones_tenants_tenant_id",
                schema: "config",
                table: "zones",
                column: "tenant_id",
                principalSchema: "platform",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Sin valor por omisión: cada fila nueva recibe su local desde la aplicación
            migrationBuilder.Sql("""
                DO $$
                DECLARE r record;
                BEGIN
                  FOR r IN SELECT table_schema, table_name FROM information_schema.columns
                           WHERE column_name = 'tenant_id' AND column_default IS NOT NULL
                  LOOP
                    EXECUTE format('ALTER TABLE %I.%I ALTER COLUMN tenant_id DROP DEFAULT', r.table_schema, r.table_name);
                  END LOOP;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_adjustments_tenants_tenant_id",
                schema: "inventory",
                table: "adjustments");

            migrationBuilder.DropForeignKey(
                name: "fk_billing_tenants_tenant_id",
                schema: "config",
                table: "billing");

            migrationBuilder.DropForeignKey(
                name: "fk_business_tenants_tenant_id",
                schema: "config",
                table: "business");

            migrationBuilder.DropForeignKey(
                name: "fk_categories_tenants_tenant_id",
                schema: "catalog",
                table: "categories");

            migrationBuilder.DropForeignKey(
                name: "fk_clients_tenants_tenant_id",
                schema: "clients",
                table: "clients");

            migrationBuilder.DropForeignKey(
                name: "fk_compatibilities_tenants_tenant_id",
                schema: "catalog",
                table: "compatibilities");

            migrationBuilder.DropForeignKey(
                name: "fk_credit_notes_tenants_tenant_id",
                schema: "returns",
                table: "credit_notes");

            migrationBuilder.DropForeignKey(
                name: "fk_cycle_count_lines_tenants_tenant_id",
                schema: "inventory",
                table: "cycle_count_lines");

            migrationBuilder.DropForeignKey(
                name: "fk_cycle_counts_tenants_tenant_id",
                schema: "inventory",
                table: "cycle_counts");

            migrationBuilder.DropForeignKey(
                name: "fk_document_sends_tenants_tenant_id",
                schema: "sales",
                table: "document_sends");

            migrationBuilder.DropForeignKey(
                name: "fk_document_views_tenants_tenant_id",
                schema: "sales",
                table: "document_views");

            migrationBuilder.DropForeignKey(
                name: "fk_documents_tenants_tenant_id",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropForeignKey(
                name: "fk_entries_tenants_tenant_id",
                schema: "audit",
                table: "entries");

            migrationBuilder.DropForeignKey(
                name: "fk_expenses_tenants_tenant_id",
                schema: "cash",
                table: "expenses");

            migrationBuilder.DropForeignKey(
                name: "fk_idempotency_tenants_tenant_id",
                schema: "integration",
                table: "idempotency");

            migrationBuilder.DropForeignKey(
                name: "fk_inbox_tenants_tenant_id",
                schema: "integration",
                table: "inbox");

            migrationBuilder.DropForeignKey(
                name: "fk_invoices_tenants_tenant_id",
                schema: "sales",
                table: "invoices");

            migrationBuilder.DropForeignKey(
                name: "fk_lines_tenants_tenant_id",
                schema: "sales",
                table: "lines");

            migrationBuilder.DropForeignKey(
                name: "fk_lost_demand_tenants_tenant_id",
                schema: "catalog",
                table: "lost_demand");

            migrationBuilder.DropForeignKey(
                name: "fk_lot_places_tenants_tenant_id",
                schema: "inventory",
                table: "lot_places");

            migrationBuilder.DropForeignKey(
                name: "fk_lots_tenants_tenant_id",
                schema: "inventory",
                table: "lots");

            migrationBuilder.DropForeignKey(
                name: "fk_moves_tenants_tenant_id",
                schema: "cash",
                table: "moves");

            migrationBuilder.DropForeignKey(
                name: "fk_outbox_tenants_tenant_id",
                schema: "integration",
                table: "outbox");

            migrationBuilder.DropForeignKey(
                name: "fk_part_requests_tenants_tenant_id",
                schema: "workshop",
                table: "part_requests");

            migrationBuilder.DropForeignKey(
                name: "fk_payments_tenants_tenant_id",
                schema: "sales",
                table: "payments");

            migrationBuilder.DropForeignKey(
                name: "fk_product_codes_tenants_tenant_id",
                schema: "catalog",
                table: "product_codes");

            migrationBuilder.DropForeignKey(
                name: "fk_product_suppliers_tenants_tenant_id",
                schema: "catalog",
                table: "product_suppliers");

            migrationBuilder.DropForeignKey(
                name: "fk_products_categories_tenant_id_category_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "fk_products_sale_units_tenant_id_sale_unit",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "fk_products_subcategories_tenant_id_subcategory_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "fk_products_tenants_tenant_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "fk_purchase_lines_tenants_tenant_id",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.DropForeignKey(
                name: "fk_purchase_orders_tenants_tenant_id",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_requests_tenants_tenant_id",
                schema: "approvals",
                table: "requests");

            migrationBuilder.DropForeignKey(
                name: "fk_reservations_tenants_tenant_id",
                schema: "inventory",
                table: "reservations");

            migrationBuilder.DropForeignKey(
                name: "fk_returns_tenants_tenant_id",
                schema: "returns",
                table: "returns");

            migrationBuilder.DropForeignKey(
                name: "fk_rules_tenants_tenant_id",
                schema: "config",
                table: "rules");

            migrationBuilder.DropForeignKey(
                name: "fk_sale_units_tenants_tenant_id",
                schema: "catalog",
                table: "sale_units");

            migrationBuilder.DropForeignKey(
                name: "fk_sequences_tenants_tenant_id",
                schema: "config",
                table: "sequences");

            migrationBuilder.DropForeignKey(
                name: "fk_sessions_tenants_tenant_id",
                schema: "cash",
                table: "sessions");

            migrationBuilder.DropForeignKey(
                name: "fk_shelves_tenants_tenant_id",
                schema: "config",
                table: "shelves");

            migrationBuilder.DropForeignKey(
                name: "fk_special_order_payments_tenants_tenant_id",
                schema: "sales",
                table: "special_order_payments");

            migrationBuilder.DropForeignKey(
                name: "fk_special_orders_tenants_tenant_id",
                schema: "sales",
                table: "special_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_movements_tenants_tenant_id",
                schema: "inventory",
                table: "stock_movements");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_units_tenants_tenant_id",
                schema: "inventory",
                table: "stock_units");

            migrationBuilder.DropForeignKey(
                name: "fk_subcategories_categories_tenant_id_category_id",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropForeignKey(
                name: "fk_subcategories_tenants_tenant_id",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropForeignKey(
                name: "fk_supplier_claims_tenants_tenant_id",
                schema: "returns",
                table: "supplier_claims");

            migrationBuilder.DropForeignKey(
                name: "fk_suppliers_tenants_tenant_id",
                schema: "purchasing",
                table: "suppliers");

            migrationBuilder.DropForeignKey(
                name: "fk_unit_events_tenants_tenant_id",
                schema: "inventory",
                table: "unit_events");

            migrationBuilder.DropForeignKey(
                name: "fk_users_tenants_tenant_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropForeignKey(
                name: "fk_zones_tenants_tenant_id",
                schema: "config",
                table: "zones");

            migrationBuilder.DropTable(
                name: "tenants",
                schema: "platform");

            migrationBuilder.DropPrimaryKey(
                name: "pk_zones",
                schema: "config",
                table: "zones");

            migrationBuilder.DropIndex(
                name: "ix_zones_tenant_id",
                schema: "config",
                table: "zones");

            migrationBuilder.DropIndex(
                name: "ix_users_tenant_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ix_unit_events_tenant_id",
                schema: "inventory",
                table: "unit_events");

            migrationBuilder.DropIndex(
                name: "ix_suppliers_code",
                schema: "purchasing",
                table: "suppliers");

            migrationBuilder.DropIndex(
                name: "ix_suppliers_tenant_id",
                schema: "purchasing",
                table: "suppliers");

            migrationBuilder.DropIndex(
                name: "ix_supplier_claims_number",
                schema: "returns",
                table: "supplier_claims");

            migrationBuilder.DropIndex(
                name: "ix_supplier_claims_tenant_id",
                schema: "returns",
                table: "supplier_claims");

            migrationBuilder.DropPrimaryKey(
                name: "pk_subcategories",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropIndex(
                name: "ix_subcategories_tenant_id",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropIndex(
                name: "ix_subcategories_tenant_id_category_id",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropIndex(
                name: "ix_stock_units_code",
                schema: "inventory",
                table: "stock_units");

            migrationBuilder.DropIndex(
                name: "ix_stock_units_tenant_id",
                schema: "inventory",
                table: "stock_units");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_tenant_id",
                schema: "inventory",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_special_orders_number",
                schema: "sales",
                table: "special_orders");

            migrationBuilder.DropIndex(
                name: "ix_special_orders_tenant_id",
                schema: "sales",
                table: "special_orders");

            migrationBuilder.DropIndex(
                name: "ix_special_order_payments_tenant_id",
                schema: "sales",
                table: "special_order_payments");

            migrationBuilder.DropPrimaryKey(
                name: "pk_shelves",
                schema: "config",
                table: "shelves");

            migrationBuilder.DropIndex(
                name: "ix_shelves_tenant_id",
                schema: "config",
                table: "shelves");

            migrationBuilder.DropIndex(
                name: "ix_sessions_number",
                schema: "cash",
                table: "sessions");

            migrationBuilder.DropIndex(
                name: "ix_sessions_tenant_id",
                schema: "cash",
                table: "sessions");

            migrationBuilder.DropIndex(
                name: "ux_sessions_one_open",
                schema: "cash",
                table: "sessions");

            migrationBuilder.DropPrimaryKey(
                name: "pk_sequences",
                schema: "config",
                table: "sequences");

            migrationBuilder.DropIndex(
                name: "ix_sequences_tenant_id",
                schema: "config",
                table: "sequences");

            migrationBuilder.DropPrimaryKey(
                name: "pk_sale_units",
                schema: "catalog",
                table: "sale_units");

            migrationBuilder.DropIndex(
                name: "ix_sale_units_tenant_id",
                schema: "catalog",
                table: "sale_units");

            migrationBuilder.DropPrimaryKey(
                name: "pk_rules",
                schema: "config",
                table: "rules");

            migrationBuilder.DropIndex(
                name: "ix_rules_tenant_id",
                schema: "config",
                table: "rules");

            migrationBuilder.DropIndex(
                name: "ix_returns_number",
                schema: "returns",
                table: "returns");

            migrationBuilder.DropIndex(
                name: "ix_returns_tenant_id",
                schema: "returns",
                table: "returns");

            migrationBuilder.DropIndex(
                name: "ix_reservations_tenant_id",
                schema: "inventory",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_requests_tenant_id",
                schema: "approvals",
                table: "requests");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_number",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_tenant_id",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_purchase_lines_tenant_id",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.DropIndex(
                name: "ix_products_key",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_products_tenant_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_products_tenant_id_category_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_products_tenant_id_sale_unit",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_products_tenant_id_subcategory_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_product_suppliers_tenant_id",
                schema: "catalog",
                table: "product_suppliers");

            migrationBuilder.DropIndex(
                name: "ix_product_codes_product_id",
                schema: "catalog",
                table: "product_codes");

            migrationBuilder.DropIndex(
                name: "ix_product_codes_product_id_code_norm_kind_supplier_id",
                schema: "catalog",
                table: "product_codes");

            migrationBuilder.DropIndex(
                name: "ix_product_codes_tenant_id",
                schema: "catalog",
                table: "product_codes");

            migrationBuilder.DropIndex(
                name: "ix_payments_tenant_id",
                schema: "sales",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "ix_part_requests_number",
                schema: "workshop",
                table: "part_requests");

            migrationBuilder.DropIndex(
                name: "ix_part_requests_tenant_id",
                schema: "workshop",
                table: "part_requests");

            migrationBuilder.DropIndex(
                name: "ix_outbox_tenant_id",
                schema: "integration",
                table: "outbox");

            migrationBuilder.DropIndex(
                name: "ix_moves_number",
                schema: "cash",
                table: "moves");

            migrationBuilder.DropIndex(
                name: "ix_moves_tenant_id",
                schema: "cash",
                table: "moves");

            migrationBuilder.DropIndex(
                name: "ix_lots_number",
                schema: "inventory",
                table: "lots");

            migrationBuilder.DropIndex(
                name: "ix_lots_tenant_id",
                schema: "inventory",
                table: "lots");

            migrationBuilder.DropIndex(
                name: "ix_lot_places_tenant_id",
                schema: "inventory",
                table: "lot_places");

            migrationBuilder.DropIndex(
                name: "ix_lost_demand_query_norm",
                schema: "catalog",
                table: "lost_demand");

            migrationBuilder.DropIndex(
                name: "ix_lost_demand_tenant_id",
                schema: "catalog",
                table: "lost_demand");

            migrationBuilder.DropIndex(
                name: "ix_lines_document_id",
                schema: "sales",
                table: "lines");

            migrationBuilder.DropIndex(
                name: "ix_lines_document_id_line_no",
                schema: "sales",
                table: "lines");

            migrationBuilder.DropIndex(
                name: "ix_lines_tenant_id",
                schema: "sales",
                table: "lines");

            migrationBuilder.DropIndex(
                name: "ix_invoices_number",
                schema: "sales",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "ix_invoices_tenant_id",
                schema: "sales",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "ix_invoices_token",
                schema: "sales",
                table: "invoices");

            migrationBuilder.DropPrimaryKey(
                name: "pk_inbox",
                schema: "integration",
                table: "inbox");

            migrationBuilder.DropIndex(
                name: "ix_inbox_tenant_id",
                schema: "integration",
                table: "inbox");

            migrationBuilder.DropPrimaryKey(
                name: "pk_idempotency",
                schema: "integration",
                table: "idempotency");

            migrationBuilder.DropIndex(
                name: "ix_idempotency_tenant_id",
                schema: "integration",
                table: "idempotency");

            migrationBuilder.DropIndex(
                name: "ix_expenses_number",
                schema: "cash",
                table: "expenses");

            migrationBuilder.DropIndex(
                name: "ix_expenses_tenant_id",
                schema: "cash",
                table: "expenses");

            migrationBuilder.DropIndex(
                name: "ix_entries_tenant_id",
                schema: "audit",
                table: "entries");

            migrationBuilder.DropIndex(
                name: "ix_documents_quote_number",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropIndex(
                name: "ix_documents_sale_number",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropIndex(
                name: "ix_documents_share_token",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropIndex(
                name: "ix_documents_tenant_id",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropIndex(
                name: "ix_document_views_tenant_id",
                schema: "sales",
                table: "document_views");

            migrationBuilder.DropIndex(
                name: "ix_document_sends_tenant_id",
                schema: "sales",
                table: "document_sends");

            migrationBuilder.DropIndex(
                name: "ix_cycle_counts_number",
                schema: "inventory",
                table: "cycle_counts");

            migrationBuilder.DropIndex(
                name: "ix_cycle_counts_shelf",
                schema: "inventory",
                table: "cycle_counts");

            migrationBuilder.DropIndex(
                name: "ix_cycle_counts_tenant_id",
                schema: "inventory",
                table: "cycle_counts");

            migrationBuilder.DropIndex(
                name: "ix_cycle_count_lines_count_id",
                schema: "inventory",
                table: "cycle_count_lines");

            migrationBuilder.DropIndex(
                name: "ix_cycle_count_lines_count_id_index",
                schema: "inventory",
                table: "cycle_count_lines");

            migrationBuilder.DropIndex(
                name: "ix_cycle_count_lines_tenant_id",
                schema: "inventory",
                table: "cycle_count_lines");

            migrationBuilder.DropIndex(
                name: "ix_credit_notes_number",
                schema: "returns",
                table: "credit_notes");

            migrationBuilder.DropIndex(
                name: "ix_credit_notes_tenant_id",
                schema: "returns",
                table: "credit_notes");

            migrationBuilder.DropIndex(
                name: "ix_compatibilities_tenant_id",
                schema: "catalog",
                table: "compatibilities");

            migrationBuilder.DropIndex(
                name: "ix_clients_autoclient_id",
                schema: "clients",
                table: "clients");

            migrationBuilder.DropIndex(
                name: "ix_clients_code",
                schema: "clients",
                table: "clients");

            migrationBuilder.DropIndex(
                name: "ix_clients_tenant_id",
                schema: "clients",
                table: "clients");

            migrationBuilder.DropPrimaryKey(
                name: "pk_categories",
                schema: "catalog",
                table: "categories");

            migrationBuilder.DropIndex(
                name: "ix_categories_tenant_id",
                schema: "catalog",
                table: "categories");

            migrationBuilder.DropPrimaryKey(
                name: "pk_business",
                schema: "config",
                table: "business");

            migrationBuilder.DropIndex(
                name: "ix_business_tenant_id",
                schema: "config",
                table: "business");

            migrationBuilder.DropPrimaryKey(
                name: "pk_billing",
                schema: "config",
                table: "billing");

            migrationBuilder.DropIndex(
                name: "ix_billing_tenant_id",
                schema: "config",
                table: "billing");

            migrationBuilder.DropIndex(
                name: "ix_adjustments_number",
                schema: "inventory",
                table: "adjustments");

            migrationBuilder.DropIndex(
                name: "ix_adjustments_tenant_id",
                schema: "inventory",
                table: "adjustments");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "config",
                table: "zones");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "unit_events");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "purchasing",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "returns",
                table: "supplier_claims");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "catalog",
                table: "subcategories");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "stock_units");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "sales",
                table: "special_orders");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "sales",
                table: "special_order_payments");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "config",
                table: "shelves");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "cash",
                table: "sessions");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "config",
                table: "sequences");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "catalog",
                table: "sale_units");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "config",
                table: "rules");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "returns",
                table: "returns");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "approvals",
                table: "requests");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "purchasing",
                table: "purchase_lines");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "catalog",
                table: "product_suppliers");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "catalog",
                table: "product_codes");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "sales",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "workshop",
                table: "part_requests");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "integration",
                table: "outbox");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "cash",
                table: "moves");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "lots");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "lot_places");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "catalog",
                table: "lost_demand");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "sales",
                table: "lines");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "sales",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "integration",
                table: "inbox");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "integration",
                table: "idempotency");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "cash",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "audit",
                table: "entries");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "sales",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "sales",
                table: "document_views");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "sales",
                table: "document_sends");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "cycle_counts");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "cycle_count_lines");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "returns",
                table: "credit_notes");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "catalog",
                table: "compatibilities");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "clients",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "catalog",
                table: "categories");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "config",
                table: "business");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "config",
                table: "billing");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "inventory",
                table: "adjustments");

            migrationBuilder.AddPrimaryKey(
                name: "pk_zones",
                schema: "config",
                table: "zones",
                column: "code");

            migrationBuilder.AddPrimaryKey(
                name: "pk_subcategories",
                schema: "catalog",
                table: "subcategories",
                column: "id");

            migrationBuilder.AddPrimaryKey(
                name: "pk_shelves",
                schema: "config",
                table: "shelves",
                column: "code");

            migrationBuilder.AddPrimaryKey(
                name: "pk_sequences",
                schema: "config",
                table: "sequences",
                column: "name");

            migrationBuilder.AddPrimaryKey(
                name: "pk_sale_units",
                schema: "catalog",
                table: "sale_units",
                column: "name");

            migrationBuilder.AddPrimaryKey(
                name: "pk_rules",
                schema: "config",
                table: "rules",
                column: "id");

            migrationBuilder.AddPrimaryKey(
                name: "pk_inbox",
                schema: "integration",
                table: "inbox",
                column: "message_id");

            migrationBuilder.AddPrimaryKey(
                name: "pk_idempotency",
                schema: "integration",
                table: "idempotency",
                column: "key");

            migrationBuilder.AddPrimaryKey(
                name: "pk_categories",
                schema: "catalog",
                table: "categories",
                column: "id");

            migrationBuilder.AddPrimaryKey(
                name: "pk_business",
                schema: "config",
                table: "business",
                column: "id");

            migrationBuilder.AddPrimaryKey(
                name: "pk_billing",
                schema: "config",
                table: "billing",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_code",
                schema: "purchasing",
                table: "suppliers",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_supplier_claims_number",
                schema: "returns",
                table: "supplier_claims",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_subcategories_category_id",
                schema: "catalog",
                table: "subcategories",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_units_code",
                schema: "inventory",
                table: "stock_units",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_special_orders_number",
                schema: "sales",
                table: "special_orders",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sessions_number",
                schema: "cash",
                table: "sessions",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_sessions_one_open",
                schema: "cash",
                table: "sessions",
                column: "status",
                unique: true,
                filter: "status = 'abierta'");

            migrationBuilder.CreateIndex(
                name: "ix_returns_number",
                schema: "returns",
                table: "returns",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_number",
                schema: "purchasing",
                table: "purchase_orders",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_key",
                schema: "catalog",
                table: "products",
                column: "key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_sale_unit",
                schema: "catalog",
                table: "products",
                column: "sale_unit");

            migrationBuilder.CreateIndex(
                name: "ix_products_subcategory_id",
                schema: "catalog",
                table: "products",
                column: "subcategory_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_codes_product_id_code_norm_kind_supplier_id",
                schema: "catalog",
                table: "product_codes",
                columns: new[] { "product_id", "code_norm", "kind", "supplier_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_part_requests_number",
                schema: "workshop",
                table: "part_requests",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_moves_number",
                schema: "cash",
                table: "moves",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lots_number",
                schema: "inventory",
                table: "lots",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lost_demand_query_norm",
                schema: "catalog",
                table: "lost_demand",
                column: "query_norm",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lines_document_id_line_no",
                schema: "sales",
                table: "lines",
                columns: new[] { "document_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoices_number",
                schema: "sales",
                table: "invoices",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoices_token",
                schema: "sales",
                table: "invoices",
                column: "token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_expenses_number",
                schema: "cash",
                table: "expenses",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_documents_quote_number",
                schema: "sales",
                table: "documents",
                column: "quote_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_documents_sale_number",
                schema: "sales",
                table: "documents",
                column: "sale_number",
                unique: true,
                filter: "sale_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_documents_share_token",
                schema: "sales",
                table: "documents",
                column: "share_token",
                unique: true,
                filter: "share_token IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_counts_number",
                schema: "inventory",
                table: "cycle_counts",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cycle_counts_shelf",
                schema: "inventory",
                table: "cycle_counts",
                column: "shelf",
                unique: true,
                filter: "status = 'en_curso'");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_count_lines_count_id_index",
                schema: "inventory",
                table: "cycle_count_lines",
                columns: new[] { "count_id", "index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_number",
                schema: "returns",
                table: "credit_notes",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clients_autoclient_id",
                schema: "clients",
                table: "clients",
                column: "autoclient_id",
                unique: true,
                filter: "autoclient_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_clients_code",
                schema: "clients",
                table: "clients",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_adjustments_number",
                schema: "inventory",
                table: "adjustments",
                column: "number",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_products_categories_category_id",
                schema: "catalog",
                table: "products",
                column: "category_id",
                principalSchema: "catalog",
                principalTable: "categories",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_products_sale_units_sale_unit",
                schema: "catalog",
                table: "products",
                column: "sale_unit",
                principalSchema: "catalog",
                principalTable: "sale_units",
                principalColumn: "name",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_products_subcategories_subcategory_id",
                schema: "catalog",
                table: "products",
                column: "subcategory_id",
                principalSchema: "catalog",
                principalTable: "subcategories",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_subcategories_categories_category_id",
                schema: "catalog",
                table: "subcategories",
                column: "category_id",
                principalSchema: "catalog",
                principalTable: "categories",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
