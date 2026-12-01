using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AutoStock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "inventory");

            migrationBuilder.EnsureSchema(
                name: "config");

            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.EnsureSchema(
                name: "clients");

            migrationBuilder.EnsureSchema(
                name: "returns");

            migrationBuilder.EnsureSchema(
                name: "sales");

            migrationBuilder.EnsureSchema(
                name: "audit");

            migrationBuilder.EnsureSchema(
                name: "cash");

            migrationBuilder.EnsureSchema(
                name: "integration");

            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.EnsureSchema(
                name: "workshop");

            migrationBuilder.EnsureSchema(
                name: "purchasing");

            migrationBuilder.EnsureSchema(
                name: "approvals");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:citext", ",,")
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateTable(
                name: "billing",
                schema: "config",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    ruc = table.Column<string>(type: "text", nullable: false),
                    dv = table.Column<string>(type: "text", nullable: false),
                    taxpayer = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    itbms_registered = table.Column<bool>(type: "boolean", nullable: false),
                    itbms_rate = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    pac_provider = table.Column<string>(type: "text", nullable: true),
                    branch = table.Column<string>(type: "text", nullable: false),
                    point = table.Column<string>(type: "text", nullable: false),
                    invoice_series = table.Column<string>(type: "text", nullable: false),
                    payment_terms = table.Column<string>(type: "text", nullable: false),
                    footer = table.Column<string>(type: "text", nullable: false),
                    currency = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing", x => x.id);
                    table.CheckConstraint("ck_billing_singleton", "id = 1");
                    table.CheckConstraint("ck_billing_taxpayer", "\"taxpayer\" IN ('natural','juridica')");
                });

            migrationBuilder.CreateTable(
                name: "business",
                schema: "config",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    trade_name = table.Column<string>(type: "text", nullable: false),
                    short_name = table.Column<string>(type: "text", nullable: false),
                    legal_name = table.Column<string>(type: "text", nullable: false),
                    activity = table.Column<string>(type: "text", nullable: false),
                    phone = table.Column<string>(type: "text", nullable: false),
                    whatsapp = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    district = table.Column<string>(type: "text", nullable: false),
                    province = table.Column<string>(type: "text", nullable: false),
                    hours = table.Column<string>(type: "text", nullable: false),
                    support_access_enabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_business", x => x.id);
                    table.CheckConstraint("ck_business_singleton", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "categories",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    examples = table.Column<string>(type: "text", nullable: true),
                    sort = table.Column<int>(type: "integer", nullable: false),
                    shelves = table.Column<List<string>>(type: "text[]", nullable: false),
                    fields = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categories", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "clients",
                schema: "clients",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    trade_name = table.Column<string>(type: "text", nullable: true),
                    doc_type = table.Column<string>(type: "text", nullable: true),
                    doc = table.Column<string>(type: "text", nullable: true),
                    dv = table.Column<string>(type: "text", nullable: true),
                    receiver = table.Column<string>(type: "text", nullable: true),
                    phones = table.Column<List<string>>(type: "text[]", nullable: false),
                    email = table.Column<string>(type: "text", nullable: true),
                    contact_name = table.Column<string>(type: "text", nullable: true),
                    contact_phone = table.Column<string>(type: "text", nullable: true),
                    channel = table.Column<string>(type: "text", nullable: true),
                    opt_in = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true),
                    vehicles = table.Column<List<string>>(type: "text[]", nullable: false),
                    origin = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    autoclient_id = table.Column<string>(type: "text", nullable: true),
                    imported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_generic = table.Column<bool>(type: "boolean", nullable: false),
                    since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    legacy_json = table.Column<string>(type: "jsonb", nullable: true),
                    address_corregimiento = table.Column<string>(type: "text", nullable: true),
                    address_district = table.Column<string>(type: "text", nullable: true),
                    address_line = table.Column<string>(type: "text", nullable: true),
                    address_province = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clients", x => x.id);
                    table.CheckConstraint("ck_clients_kind", "\"kind\" IN ('natural','juridica','extranjero')");
                    table.CheckConstraint("ck_clients_origin", "\"origin\" IN ('manual','taller')");
                });

            migrationBuilder.CreateTable(
                name: "cycle_counts",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    shelf = table.Column<string>(type: "text", nullable: false),
                    zone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    blind = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    started_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    started_by_name = table.Column<string>(type: "text", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    summary_json = table.Column<string>(type: "jsonb", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cycle_counts", x => x.id);
                    table.CheckConstraint("ck_cycle_counts_status", "\"status\" IN ('en_curso','cerrado')");
                    table.CheckConstraint("ck_cycle_counts_zone", "\"zone\" IN ('a','b','c')");
                });

            migrationBuilder.CreateTable(
                name: "entries",
                schema: "audit",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "text", nullable: false),
                    area = table.Column<string>(type: "text", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    entity_type = table.Column<string>(type: "text", nullable: false),
                    entity_id = table.Column<string>(type: "text", nullable: true),
                    entity_ref = table.Column<string>(type: "text", nullable: true),
                    before = table.Column<string>(type: "jsonb", nullable: true),
                    after = table.Column<string>(type: "jsonb", nullable: true),
                    detail = table.Column<string>(type: "text", nullable: true),
                    ip = table.Column<string>(type: "text", nullable: true),
                    correlation_id = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_entries", x => x.id);
                    table.CheckConstraint("ck_entries_actor_type", "\"actor_type\" IN ('user','support','system','auto_client')");
                });

            migrationBuilder.CreateTable(
                name: "idempotency",
                schema: "integration",
                columns: table => new
                {
                    key = table.Column<string>(type: "text", nullable: false),
                    principal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_hash = table.Column<string>(type: "text", nullable: false),
                    status_code = table.Column<int>(type: "integer", nullable: false),
                    response_body = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idempotency", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "inbox",
                schema: "integration",
                columns: table => new
                {
                    message_id = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox", x => x.message_id);
                });

            migrationBuilder.CreateTable(
                name: "login_otps",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    principal_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    code_hash = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_login_otps", x => x.id);
                    table.CheckConstraint("ck_login_otps_principal_type", "\"principal_type\" IN ('user','support')");
                });

            migrationBuilder.CreateTable(
                name: "lost_demand",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    query = table.Column<string>(type: "text", nullable: false),
                    query_norm = table.Column<string>(type: "text", nullable: false),
                    times = table.Column<int>(type: "integer", nullable: false),
                    last_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_by_name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lost_demand", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "integration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    type = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "password_resets",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    requested_by_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    requested_by_name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_password_resets", x => x.id);
                    table.CheckConstraint("ck_password_resets_requested_by_type", "\"requested_by_type\" IN ('user','support','system','auto_client')");
                });

            migrationBuilder.CreateTable(
                name: "requests",
                schema: "approvals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_ref = table.Column<string>(type: "text", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    flags = table.Column<List<string>>(type: "text[]", nullable: false),
                    requested_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "text", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_requests", x => x.id);
                    table.CheckConstraint("ck_requests_kind", "\"kind\" IN ('compra','gasto','ajuste','conteo','precio','compat','taller','nota','pedido','caja','deposito')");
                    table.CheckConstraint("ck_requests_status", "\"status\" IN ('pendiente','aprobada','rechazada')");
                });

            migrationBuilder.CreateTable(
                name: "rules",
                schema: "config",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    price_limit_pct = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    price_limit_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    workshop_threshold = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    special_order_min_deposit_pct = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    cash_opening = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    cash_diff_limit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    cash_cap = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    quote_valid_days = table.Column<int>(type: "integer", nullable: false),
                    quote_reserve_days = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rules", x => x.id);
                    table.CheckConstraint("ck_rules_singleton", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "sale_units",
                schema: "catalog",
                columns: table => new
                {
                    name = table.Column<string>(type: "text", nullable: false),
                    allows_decimals = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sale_units", x => x.name);
                });

            migrationBuilder.CreateTable(
                name: "sequences",
                schema: "config",
                columns: table => new
                {
                    name = table.Column<string>(type: "text", nullable: false),
                    prefix = table.Column<string>(type: "text", nullable: false),
                    next = table.Column<long>(type: "bigint", nullable: false),
                    pad = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sequences", x => x.name);
                });

            migrationBuilder.CreateTable(
                name: "sessions",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    opened_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    opened_by_name = table.Column<string>(type: "text", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    opening_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    opening_count_json = table.Column<string>(type: "jsonb", nullable: true),
                    opening_expected_from = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    opening_note = table.Column<string>(type: "text", nullable: true),
                    expected_json = table.Column<string>(type: "jsonb", nullable: true),
                    counted_json = table.Column<string>(type: "jsonb", nullable: true),
                    cash_count_json = table.Column<string>(type: "jsonb", nullable: true),
                    difference = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    left_in_drawer = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    deposit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    close_note = table.Column<string>(type: "text", nullable: true),
                    review = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    review_note = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_by_name = table.Column<string>(type: "text", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reviewed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sessions", x => x.id);
                    table.CheckConstraint("ck_sessions_review", "\"review\" IN ('por_aprobar','aprobada','rechazada')");
                    table.CheckConstraint("ck_sessions_status", "\"status\" IN ('abierta','cerrada')");
                });

            migrationBuilder.CreateTable(
                name: "sessions",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    principal_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    refresh_hash = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ip = table.Column<string>(type: "text", nullable: true),
                    user_agent = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sessions1", x => x.id);
                    table.CheckConstraint("ck_sessions_principal_type", "\"principal_type\" IN ('user','support')");
                });

            migrationBuilder.CreateTable(
                name: "shelves",
                schema: "config",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shelves", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    contact = table.Column<string>(type: "text", nullable: true),
                    phone = table.Column<string>(type: "text", nullable: true),
                    email = table.Column<string>(type: "text", nullable: true),
                    city = table.Column<string>(type: "text", nullable: true),
                    lead_days = table.Column<int>(type: "integer", nullable: false),
                    terms = table.Column<string>(type: "text", nullable: true),
                    rating = table.Column<decimal>(type: "numeric(3,1)", precision: 3, scale: 1, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    categories = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suppliers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "support_accounts",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "citext", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    security_stamp = table.Column<string>(type: "text", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    last_login_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_support_accounts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "trusted_devices",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    principal_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    token_hash = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    label = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trusted_devices", x => x.id);
                    table.CheckConstraint("ck_trusted_devices_principal_type", "\"principal_type\" IN ('user','support')");
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    email = table.Column<string>(type: "citext", nullable: false),
                    phone = table.Column<string>(type: "text", nullable: true),
                    role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: true),
                    security_stamp = table.Column<string>(type: "text", nullable: false),
                    failed_logins = table.Column<int>(type: "integer", nullable: false),
                    locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_login_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    autoclient_worker_id = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("ck_users_role", "\"role\" IN ('admin','secretaria','mecanico')");
                });

            migrationBuilder.CreateTable(
                name: "vehicle_models",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    make = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vehicle_models", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zones",
                schema: "config",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    hint = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zones", x => x.code);
                    table.CheckConstraint("ck_zones_code", "\"code\" IN ('a','b','c')");
                });

            migrationBuilder.CreateTable(
                name: "subcategories",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    category_id = table.Column<string>(type: "character varying(60)", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    shelves = table.Column<List<string>>(type: "text[]", nullable: false),
                    fields = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subcategories", x => x.id);
                    table.ForeignKey(
                        name: "fk_subcategories_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "catalog",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "documents",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_number = table.Column<string>(type: "text", nullable: false),
                    sale_number = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vehicle = table.Column<string>(type: "text", nullable: true),
                    origin = table.Column<string>(type: "text", nullable: false),
                    seller_id = table.Column<Guid>(type: "uuid", nullable: true),
                    seller_name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    discount_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    discount_value = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    discount_reason = table.Column<string>(type: "text", nullable: true),
                    discount_by_name = table.Column<string>(type: "text", nullable: true),
                    gross = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    discount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    share_token = table.Column<string>(type: "text", nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reserved_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reject_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    reject_note = table.Column<string>(type: "text", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by_name = table.Column<string>(type: "text", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    delivered_by_name = table.Column<string>(type: "text", nullable: true),
                    price_authorized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    price_authorized_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    price_authorized_by_name = table.Column<string>(type: "text", nullable: true),
                    rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejected_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rejected_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_documents", x => x.id);
                    table.CheckConstraint("ck_documents_discount_mode", "\"discount_mode\" IN ('pct','amount')");
                    table.CheckConstraint("ck_documents_reject_reason", "\"reject_reason\" IN ('precio','no_necesita','otro_lugar','tiempo','otro')");
                    table.CheckConstraint("ck_documents_sale_number", "status <> 'facturada' OR sale_number IS NOT NULL");
                    table.CheckConstraint("ck_documents_status", "\"status\" IN ('precio_por_autorizar','borrador','enviada','aprobada','facturada','rechazada','vencida')");
                    table.CheckConstraint("ck_documents_totals", "total >= 0 AND discount >= 0 AND discount <= gross");
                    table.ForeignKey(
                        name: "fk_documents_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "clients",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "expenses",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    concept = table.Column<string>(type: "text", nullable: false),
                    category = table.Column<string>(type: "text", nullable: false),
                    area = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    share_pct = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    requested_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "text", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    cash_session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_by_name = table.Column<string>(type: "text", nullable: true),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paid_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    paid_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expenses", x => x.id);
                    table.CheckConstraint("ck_expenses_amount", "amount > 0 AND share_pct BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_expenses_area", "\"area\" IN ('repuestos','taller','compartido')");
                    table.CheckConstraint("ck_expenses_status", "\"status\" IN ('solicitado','aprobado','rechazado','pagado')");
                    table.ForeignKey(
                        name: "fk_expenses_sessions_cash_session_id",
                        column: x => x.cash_session_id,
                        principalSchema: "cash",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "moves",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    @ref = table.Column<string>(name: "ref", type: "text", nullable: true),
                    by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    by_name = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    confirmed_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moves", x => x.id);
                    table.CheckConstraint("ck_moves_amount", "amount > 0");
                    table.CheckConstraint("ck_moves_method", "\"method\" IN ('efectivo','tarjeta','yappy','transferencia')");
                    table.CheckConstraint("ck_moves_status", "\"status\" IN ('registrado','por_confirmar','depositado','no_depositado')");
                    table.CheckConstraint("ck_moves_type", "\"type\" IN ('cambio','retiro','devolucion')");
                    table.ForeignKey(
                        name: "fk_moves_cash_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "cash",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_orders",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    requested_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_by_name = table.Column<string>(type: "text", nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sent_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_orders", x => x.id);
                    table.CheckConstraint("ck_purchase_orders_status", "\"status\" IN ('pendiente','aprobada','rechazada','enviada','parcial','recibida')");
                    table.ForeignKey(
                        name: "fk_purchase_orders_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "special_orders",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "text", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    eta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_by_name = table.Column<string>(type: "text", nullable: true),
                    notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notified_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notified_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_special_orders", x => x.id);
                    table.CheckConstraint("ck_special_orders_status", "\"status\" IN ('por_autorizar','abonado','solicitado','recibido','entregado','cancelado')");
                    table.ForeignKey(
                        name: "fk_special_orders_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "clients",
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_special_orders_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "products",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    family_code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    brand = table.Column<string>(type: "text", nullable: true),
                    brand_pending = table.Column<bool>(type: "boolean", nullable: false),
                    category_id = table.Column<string>(type: "character varying(60)", nullable: false),
                    subcategory_id = table.Column<string>(type: "character varying(60)", nullable: true),
                    sale_unit = table.Column<string>(type: "text", nullable: false),
                    track_units = table.Column<bool>(type: "boolean", nullable: false),
                    unit_system = table.Column<string>(type: "text", nullable: true),
                    barcode = table.Column<string>(type: "text", nullable: true),
                    cost = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    min_qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_special = table.Column<bool>(type: "boolean", nullable: false),
                    oem_pending = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    location = table.Column<string>(type: "text", nullable: true),
                    last_count_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    specs_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_products", x => x.id);
                    table.CheckConstraint("ck_products_active_price", "status <> 'activo' OR price > 0");
                    table.CheckConstraint("ck_products_price", "price >= 0 AND cost >= 0 AND min_qty >= 0");
                    table.CheckConstraint("ck_products_status", "\"status\" IN ('activo','borrador','inactivo')");
                    table.ForeignKey(
                        name: "fk_products_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "catalog",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_products_sale_units_sale_unit",
                        column: x => x.sale_unit,
                        principalSchema: "catalog",
                        principalTable: "sale_units",
                        principalColumn: "name",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_products_subcategories_subcategory_id",
                        column: x => x.subcategory_id,
                        principalSchema: "catalog",
                        principalTable: "subcategories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "document_sends",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    to = table.Column<string>(type: "text", nullable: false),
                    by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    by_name = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_sends", x => x.id);
                    table.CheckConstraint("ck_document_sends_channel", "\"channel\" IN ('whatsapp','correo')");
                    table.CheckConstraint("ck_document_sends_kind", "\"kind\" IN ('cotizacion','factura')");
                    table.ForeignKey(
                        name: "fk_document_sends_documents_document_id",
                        column: x => x.document_id,
                        principalSchema: "sales",
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "document_views",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_views", x => x.id);
                    table.CheckConstraint("ck_document_views_kind", "\"kind\" IN ('cotizacion','factura')");
                    table.ForeignKey(
                        name: "fk_document_views_documents_document_id",
                        column: x => x.document_id,
                        principalSchema: "sales",
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoices",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    token = table.Column<string>(type: "text", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fiscal_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    cufe = table.Column<string>(type: "text", nullable: true),
                    qr_url = table.Column<string>(type: "text", nullable: true),
                    pac_response_json = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoices", x => x.id);
                    table.CheckConstraint("ck_invoices_fiscal_status", "\"fiscal_status\" IN ('sin_pac','pendiente','enviada','autorizada','rechazada')");
                    table.ForeignKey(
                        name: "fk_invoices_documents_document_id",
                        column: x => x.document_id,
                        principalSchema: "sales",
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cash_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    reference = table.Column<string>(type: "text", nullable: true),
                    received_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    received_by_name = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    verified = table.Column<bool>(type: "boolean", nullable: false),
                    rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejected_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rejected_by_name = table.Column<string>(type: "text", nullable: true),
                    verified_stamp_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    verified_stamp_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_stamp_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payments", x => x.id);
                    table.CheckConstraint("ck_payments_amount", "amount > 0");
                    table.CheckConstraint("ck_payments_method", "\"method\" IN ('efectivo','tarjeta','yappy','transferencia')");
                    table.ForeignKey(
                        name: "fk_payments_documents_document_id",
                        column: x => x.document_id,
                        principalSchema: "sales",
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_payments_sessions_cash_session_id",
                        column: x => x.cash_session_id,
                        principalSchema: "cash",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "special_order_payments",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cash_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    reference = table.Column<string>(type: "text", nullable: true),
                    by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    by_name = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_special_order_payments", x => x.id);
                    table.CheckConstraint("ck_special_order_payments_amount", "amount > 0");
                    table.CheckConstraint("ck_special_order_payments_method", "\"method\" IN ('efectivo','tarjeta','yappy','transferencia')");
                    table.ForeignKey(
                        name: "fk_special_order_payments_sessions_cash_session_id",
                        column: x => x.cash_session_id,
                        principalSchema: "cash",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_special_order_payments_special_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "sales",
                        principalTable: "special_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "adjustments",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    code = table.Column<string>(type: "text", nullable: true),
                    system = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    counted = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    cause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    count_id = table.Column<Guid>(type: "uuid", nullable: true),
                    count_ref = table.Column<string>(type: "text", nullable: true),
                    return_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "text", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_adjustments", x => x.id);
                    table.CheckConstraint("ck_adjustments_cause", "\"cause\" IN ('otra_ubicacion','danada','compra','devolucion','error_registro','robo','sin_identificar','baja')");
                    table.CheckConstraint("ck_adjustments_status", "\"status\" IN ('pendiente','aprobado','rechazado')");
                    table.CheckConstraint("ck_adjustments_zone", "\"zone\" IN ('a','b','c')");
                    table.ForeignKey(
                        name: "fk_adjustments_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "compatibilities",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    make = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "text", nullable: false),
                    years = table.Column<string>(type: "text", nullable: true),
                    engine = table.Column<string>(type: "text", nullable: true),
                    position = table.Column<string>(type: "text", nullable: true),
                    source = table.Column<string>(type: "text", nullable: true),
                    evidence = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    supersedes_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proposed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proposed_by_name = table.Column<string>(type: "text", nullable: false),
                    proposed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_compatibilities", x => x.id);
                    table.CheckConstraint("ck_compatibilities_status", "\"status\" IN ('pendiente','aprobada','insuficiente','incompatible','suspendida','universal')");
                    table.ForeignKey(
                        name: "fk_compatibilities_compatibilities_supersedes_id",
                        column: x => x.supersedes_id,
                        principalSchema: "catalog",
                        principalTable: "compatibilities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_compatibilities_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cycle_count_lines",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    count_id = table.Column<Guid>(type: "uuid", nullable: false),
                    index = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    zone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    system = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    counted = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    recount = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    extra = table.Column<bool>(type: "boolean", nullable: false),
                    cause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    cause_note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cycle_count_lines", x => x.id);
                    table.CheckConstraint("ck_cycle_count_lines_cause", "\"cause\" IN ('otra_ubicacion','danada','compra','devolucion','error_registro','robo','sin_identificar','baja')");
                    table.CheckConstraint("ck_cycle_count_lines_zone", "\"zone\" IN ('a','b','c')");
                    table.ForeignKey(
                        name: "fk_cycle_count_lines_cycle_counts_count_id",
                        column: x => x.count_id,
                        principalSchema: "inventory",
                        principalTable: "cycle_counts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_cycle_count_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lines",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "text", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    cost = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    list_price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    price_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    price_authorized = table.Column<bool>(type: "boolean", nullable: false),
                    external_ref = table.Column<string>(type: "text", nullable: true),
                    external_supplier = table.Column<string>(type: "text", nullable: true),
                    picks_json = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lines", x => x.id);
                    table.CheckConstraint("ck_lines_price_kind", "\"price_kind\" IN ('normal','ajuste','limite','bajo_costo')");
                    table.CheckConstraint("ck_lines_qty", "qty > 0 AND price >= 0");
                    table.ForeignKey(
                        name: "fk_lines_documents_document_id",
                        column: x => x.document_id,
                        principalSchema: "sales",
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lots",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_ref = table.Column<string>(type: "text", nullable: true),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    received_by_name = table.Column<string>(type: "text", nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    qty_in = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    delivered_by = table.Column<string>(type: "text", nullable: true),
                    supplier_invoice = table.Column<string>(type: "text", nullable: true),
                    pack_size = table.Column<int>(type: "integer", nullable: true),
                    units_created = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lots", x => x.id);
                    table.CheckConstraint("ck_lots_origin", "\"origin\" IN ('compra','devolucion','ajuste','inicial','garantia')");
                    table.ForeignKey(
                        name: "fk_lots_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lots_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lots_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "part_requests",
                schema: "workshop",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    work_order = table.Column<string>(type: "text", nullable: false),
                    vehicle = table.Column<string>(type: "text", nullable: true),
                    mechanic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    mechanic_name = table.Column<string>(type: "text", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    order_cost_before = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    autoclient_ref = table.Column<string>(type: "text", nullable: true),
                    decision_note = table.Column<string>(type: "text", nullable: true),
                    picks_json = table.Column<string>(type: "jsonb", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_by_name = table.Column<string>(type: "text", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    delivered_by_name = table.Column<string>(type: "text", nullable: true),
                    installed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    installed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    installed_by_name = table.Column<string>(type: "text", nullable: true),
                    reserved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reserved_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reserved_by_name = table.Column<string>(type: "text", nullable: true),
                    returned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    returned_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    returned_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_part_requests", x => x.id);
                    table.CheckConstraint("ck_part_requests_status", "\"status\" IN ('pendiente_aprobacion','solicitada','reservada','entregada','instalada','devuelta','rechazada')");
                    table.ForeignKey(
                        name: "fk_part_requests_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_codes",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    code_norm = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    maker = table.Column<string>(type: "text", nullable: true),
                    relation = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    by_name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_codes", x => x.id);
                    table.CheckConstraint("ck_product_codes_kind", "\"kind\" IN ('oem_principal','oem_adicional','alterno','proveedor')");
                    table.CheckConstraint("ck_product_codes_status", "\"status\" IN ('pendiente','verificada','rechazada')");
                    table.ForeignKey(
                        name: "fk_product_codes_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_product_codes_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_suppliers",
                schema: "catalog",
                columns: table => new
                {
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_suppliers", x => new { x.product_id, x.supplier_id });
                    table.ForeignKey(
                        name: "fk_product_suppliers_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_product_suppliers_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_lines",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    received = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    pack_size = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_lines", x => x.id);
                    table.CheckConstraint("ck_purchase_lines_received", "received >= 0 AND received <= qty");
                    table.ForeignKey(
                        name: "fk_purchase_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_lines_purchase_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reservations",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_ref = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    release_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reservations", x => x.id);
                    table.CheckConstraint("ck_reservations_kind", "\"kind\" IN ('venta','taller')");
                    table.CheckConstraint("ck_reservations_qty", "qty > 0");
                    table.ForeignKey(
                        name: "fk_reservations_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "returns",
                schema: "returns",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sale_ref = table.Column<string>(type: "text", nullable: true),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    unit_codes = table.Column<List<string>>(type: "text[]", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    received_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    received_by_name = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolution = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    resolution_note = table.Column<string>(type: "text", nullable: true),
                    exchange_unit_codes = table.Column<List<string>>(type: "text[]", nullable: false),
                    cause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    works = table.Column<bool>(type: "boolean", nullable: true),
                    outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    verification_note = table.Column<string>(type: "text", nullable: true),
                    claim_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_by_name = table.Column<string>(type: "text", nullable: true),
                    verified_stamp_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    verified_stamp_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_stamp_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_returns", x => x.id);
                    table.CheckConstraint("ck_returns_cause", "\"cause\" IN ('fabrica','local','cliente')");
                    table.CheckConstraint("ck_returns_kind", "\"kind\" IN ('garantia','cambio','error')");
                    table.CheckConstraint("ck_returns_outcome", "\"outcome\" IN ('garantia','reintegrar','baja')");
                    table.CheckConstraint("ck_returns_resolution", "\"resolution\" IN ('nota','cambio','no_procede')");
                    table.CheckConstraint("ck_returns_status", "\"status\" IN ('recibida','por_verificar','en_garantia','cerrada')");
                    table.ForeignKey(
                        name: "fk_returns_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_returns_sales_document_id",
                        column: x => x.document_id,
                        principalSchema: "sales",
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    from = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    to = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    from_code = table.Column<string>(type: "text", nullable: true),
                    to_code = table.Column<string>(type: "text", nullable: true),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unit_codes = table.Column<List<string>>(type: "text[]", nullable: false),
                    @ref = table.Column<string>(name: "ref", type: "text", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    flag = table.Column<bool>(type: "boolean", nullable: false),
                    by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    by_name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_movements", x => x.id);
                    table.CheckConstraint("ck_stock_movements_from", "\"from\" IN ('a','b','c')");
                    table.CheckConstraint("ck_stock_movements_to", "\"to\" IN ('a','b','c')");
                    table.CheckConstraint("ck_stock_movements_type", "\"type\" IN ('entrada','salida','reserva','libera_reserva','traslado','a_cuarentena','ajuste','entrega_taller','devolucion','cambio_al_cliente','regresa_al_cliente','envio_proveedor','reubicacion')");
                    table.ForeignKey(
                        name: "fk_stock_movements_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_claims",
                schema: "returns",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    return_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    unit_codes = table.Column<List<string>>(type: "text[]", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    answer_note = table.Column<string>(type: "text", nullable: true),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    answered_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    answered_by_name = table.Column<string>(type: "text", nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sent_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_claims", x => x.id);
                    table.CheckConstraint("ck_supplier_claims_status", "\"status\" IN ('por_enviar','enviada','repuesta','credito','rechazada')");
                    table.ForeignKey(
                        name: "fk_supplier_claims_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_claims_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lot_places",
                schema: "inventory",
                columns: table => new
                {
                    lot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    zone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    qty = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lot_places", x => new { x.lot_id, x.code });
                    table.CheckConstraint("ck_lot_places_qty", "qty >= 0");
                    table.CheckConstraint("ck_lot_places_zone", "\"zone\" IN ('a','b','c')");
                    table.ForeignKey(
                        name: "fk_lot_places_lots_lot_id",
                        column: x => x.lot_id,
                        principalSchema: "inventory",
                        principalTable: "lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stock_units",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    n = table.Column<int>(type: "integer", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    location = table.Column<string>(type: "text", nullable: true),
                    zone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    pack = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    serial = table.Column<string>(type: "text", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    claim_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    claim_reason = table.Column<string>(type: "text", nullable: true),
                    out_ref = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_units", x => x.id);
                    table.CheckConstraint("ck_stock_units_pack", "\"pack\" IN ('cerrada','abierta','sin_caja')");
                    table.CheckConstraint("ck_stock_units_status", "\"status\" IN ('en_bodega','vendida','taller','baja','proveedor')");
                    table.CheckConstraint("ck_stock_units_zone", "\"zone\" IN ('a','b','c')");
                    table.ForeignKey(
                        name: "fk_stock_units_lots_lot_id",
                        column: x => x.lot_id,
                        principalSchema: "inventory",
                        principalTable: "lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credit_notes",
                schema: "returns",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    requested_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "text", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    refunded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    refund_move_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_by_name = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credit_notes", x => x.id);
                    table.CheckConstraint("ck_credit_notes_status", "\"status\" IN ('por_aprobar','emitida','rechazada')");
                    table.ForeignKey(
                        name: "fk_credit_notes_returns_return_id",
                        column: x => x.return_id,
                        principalSchema: "returns",
                        principalTable: "returns",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "unit_events",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    @ref = table.Column<string>(name: "ref", type: "text", nullable: true),
                    from = table.Column<string>(type: "text", nullable: true),
                    to = table.Column<string>(type: "text", nullable: true),
                    by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    by_name = table.Column<string>(type: "text", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_unit_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_unit_events_stock_units_unit_id",
                        column: x => x.unit_id,
                        principalSchema: "inventory",
                        principalTable: "stock_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_adjustments_count_id",
                schema: "inventory",
                table: "adjustments",
                column: "count_id");

            migrationBuilder.CreateIndex(
                name: "ix_adjustments_number",
                schema: "inventory",
                table: "adjustments",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_adjustments_product_id",
                schema: "inventory",
                table: "adjustments",
                column: "product_id");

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
                name: "ix_clients_doc",
                schema: "clients",
                table: "clients",
                column: "doc");

            migrationBuilder.CreateIndex(
                name: "ix_clients_name",
                schema: "clients",
                table: "clients",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_compatibilities_make_model",
                schema: "catalog",
                table: "compatibilities",
                columns: new[] { "make", "model" });

            migrationBuilder.CreateIndex(
                name: "ix_compatibilities_product_id",
                schema: "catalog",
                table: "compatibilities",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_compatibilities_supersedes_id",
                schema: "catalog",
                table: "compatibilities",
                column: "supersedes_id");

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_number",
                schema: "returns",
                table: "credit_notes",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_credit_notes_return_id",
                schema: "returns",
                table: "credit_notes",
                column: "return_id");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_count_lines_count_id_index",
                schema: "inventory",
                table: "cycle_count_lines",
                columns: new[] { "count_id", "index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cycle_count_lines_product_id",
                schema: "inventory",
                table: "cycle_count_lines",
                column: "product_id");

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
                name: "ix_document_sends_document_id",
                schema: "sales",
                table: "document_sends",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_document_views_document_id",
                schema: "sales",
                table: "document_views",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_documents_client_id",
                schema: "sales",
                table: "documents",
                column: "client_id");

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
                name: "ix_documents_status_valid_until",
                schema: "sales",
                table: "documents",
                columns: new[] { "status", "valid_until" });

            migrationBuilder.CreateIndex(
                name: "ix_entries_area_at",
                schema: "audit",
                table: "entries",
                columns: new[] { "area", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_entries_entity_ref",
                schema: "audit",
                table: "entries",
                column: "entity_ref");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_cash_session_id",
                schema: "cash",
                table: "expenses",
                column: "cash_session_id");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_number",
                schema: "cash",
                table: "expenses",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_created_at",
                schema: "integration",
                table: "idempotency",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_document_id",
                schema: "sales",
                table: "invoices",
                column: "document_id",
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
                name: "ix_lines_document_id_line_no",
                schema: "sales",
                table: "lines",
                columns: new[] { "document_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lines_product_id",
                schema: "sales",
                table: "lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_lost_demand_query_norm",
                schema: "catalog",
                table: "lost_demand",
                column: "query_norm",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lot_places_code",
                schema: "inventory",
                table: "lot_places",
                column: "code");

            migrationBuilder.CreateIndex(
                name: "ix_lots_number",
                schema: "inventory",
                table: "lots",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lots_product_id_received_at",
                schema: "inventory",
                table: "lots",
                columns: new[] { "product_id", "received_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lots_purchase_order_id",
                schema: "inventory",
                table: "lots",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_lots_supplier_id",
                schema: "inventory",
                table: "lots",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_moves_number",
                schema: "cash",
                table: "moves",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_moves_session_id",
                schema: "cash",
                table: "moves",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_next_attempt_at",
                schema: "integration",
                table: "outbox",
                column: "next_attempt_at",
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_part_requests_number",
                schema: "workshop",
                table: "part_requests",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_part_requests_product_id",
                schema: "workshop",
                table: "part_requests",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_part_requests_work_order",
                schema: "workshop",
                table: "part_requests",
                column: "work_order");

            migrationBuilder.CreateIndex(
                name: "ix_password_resets_token_hash",
                schema: "identity",
                table: "password_resets",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payments_cash_session_id",
                schema: "sales",
                table: "payments",
                column: "cash_session_id");

            migrationBuilder.CreateIndex(
                name: "ix_payments_document_id",
                schema: "sales",
                table: "payments",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_codes_code_norm",
                schema: "catalog",
                table: "product_codes",
                column: "code_norm")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_product_codes_product_id_code_norm_kind_supplier_id",
                schema: "catalog",
                table: "product_codes",
                columns: new[] { "product_id", "code_norm", "kind", "supplier_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_product_codes_supplier_id",
                schema: "catalog",
                table: "product_codes",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_suppliers_supplier_id",
                schema: "catalog",
                table: "product_suppliers",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_barcode",
                schema: "catalog",
                table: "products",
                column: "barcode");

            migrationBuilder.CreateIndex(
                name: "ix_products_category_id",
                schema: "catalog",
                table: "products",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_family_code",
                schema: "catalog",
                table: "products",
                column: "family_code");

            migrationBuilder.CreateIndex(
                name: "ix_products_key",
                schema: "catalog",
                table: "products",
                column: "key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_name",
                schema: "catalog",
                table: "products",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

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
                name: "ix_purchase_lines_order_id",
                schema: "purchasing",
                table: "purchase_lines",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_lines_product_id",
                schema: "purchasing",
                table: "purchase_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_number",
                schema: "purchasing",
                table: "purchase_orders",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_supplier_id",
                schema: "purchasing",
                table: "purchase_orders",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_requests_status_requested_at",
                schema: "approvals",
                table: "requests",
                columns: new[] { "status", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_requests_subject_id",
                schema: "approvals",
                table: "requests",
                column: "subject_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_product_id_released_at",
                schema: "inventory",
                table: "reservations",
                columns: new[] { "product_id", "released_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_source_id",
                schema: "inventory",
                table: "reservations",
                column: "source_id");

            migrationBuilder.CreateIndex(
                name: "ix_returns_document_id",
                schema: "returns",
                table: "returns",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_returns_number",
                schema: "returns",
                table: "returns",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_returns_product_id",
                schema: "returns",
                table: "returns",
                column: "product_id");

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
                name: "ix_sessions_principal_id_revoked_at",
                schema: "identity",
                table: "sessions",
                columns: new[] { "principal_id", "revoked_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sessions_refresh_hash",
                schema: "identity",
                table: "sessions",
                column: "refresh_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_special_order_payments_cash_session_id",
                schema: "sales",
                table: "special_order_payments",
                column: "cash_session_id");

            migrationBuilder.CreateIndex(
                name: "ix_special_order_payments_order_id",
                schema: "sales",
                table: "special_order_payments",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_special_orders_client_id",
                schema: "sales",
                table: "special_orders",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_special_orders_number",
                schema: "sales",
                table: "special_orders",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_special_orders_supplier_id",
                schema: "sales",
                table: "special_orders",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_product_id_at",
                schema: "inventory",
                table: "stock_movements",
                columns: new[] { "product_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_ref",
                schema: "inventory",
                table: "stock_movements",
                column: "ref");

            migrationBuilder.CreateIndex(
                name: "ix_stock_units_code",
                schema: "inventory",
                table: "stock_units",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_units_lot_id",
                schema: "inventory",
                table: "stock_units",
                column: "lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_units_product_id_status",
                schema: "inventory",
                table: "stock_units",
                columns: new[] { "product_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_subcategories_category_id",
                schema: "catalog",
                table: "subcategories",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_claims_number",
                schema: "returns",
                table: "supplier_claims",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_supplier_claims_product_id",
                schema: "returns",
                table: "supplier_claims",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_claims_supplier_id",
                schema: "returns",
                table: "supplier_claims",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_code",
                schema: "purchasing",
                table: "suppliers",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_support_accounts_email",
                schema: "identity",
                table: "support_accounts",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trusted_devices_principal_id_token_hash",
                schema: "identity",
                table: "trusted_devices",
                columns: new[] { "principal_id", "token_hash" });

            migrationBuilder.CreateIndex(
                name: "ix_unit_events_unit_id",
                schema: "inventory",
                table: "unit_events",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_email",
                schema: "identity",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_models_make_model",
                schema: "catalog",
                table: "vehicle_models",
                columns: new[] { "make", "model" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "adjustments",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "billing",
                schema: "config");

            migrationBuilder.DropTable(
                name: "business",
                schema: "config");

            migrationBuilder.DropTable(
                name: "compatibilities",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "credit_notes",
                schema: "returns");

            migrationBuilder.DropTable(
                name: "cycle_count_lines",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "document_sends",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "document_views",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "entries",
                schema: "audit");

            migrationBuilder.DropTable(
                name: "expenses",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "idempotency",
                schema: "integration");

            migrationBuilder.DropTable(
                name: "inbox",
                schema: "integration");

            migrationBuilder.DropTable(
                name: "invoices",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "lines",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "login_otps",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "lost_demand",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "lot_places",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "moves",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "outbox",
                schema: "integration");

            migrationBuilder.DropTable(
                name: "part_requests",
                schema: "workshop");

            migrationBuilder.DropTable(
                name: "password_resets",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "payments",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "product_codes",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "product_suppliers",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "purchase_lines",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "requests",
                schema: "approvals");

            migrationBuilder.DropTable(
                name: "reservations",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "rules",
                schema: "config");

            migrationBuilder.DropTable(
                name: "sequences",
                schema: "config");

            migrationBuilder.DropTable(
                name: "sessions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "shelves",
                schema: "config");

            migrationBuilder.DropTable(
                name: "special_order_payments",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "supplier_claims",
                schema: "returns");

            migrationBuilder.DropTable(
                name: "support_accounts",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "trusted_devices",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "unit_events",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "users",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "vehicle_models",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "zones",
                schema: "config");

            migrationBuilder.DropTable(
                name: "returns",
                schema: "returns");

            migrationBuilder.DropTable(
                name: "cycle_counts",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "sessions",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "special_orders",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "stock_units",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "documents",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "lots",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "clients",
                schema: "clients");

            migrationBuilder.DropTable(
                name: "products",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "purchase_orders",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "sale_units",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "subcategories",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "suppliers",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "categories",
                schema: "catalog");
        }
    }
}
