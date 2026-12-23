using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Boilerplate.Modules.Billing.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "billing");

            migrationBuilder.CreateSequence(
                name: "EntityFrameworkHiLoSequence",
                schema: "billing",
                incrementBy: 10);

            migrationBuilder.CreateTable(
                name: "audit_logs",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_name = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    action = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    before = table.Column<string>(type: "jsonb", nullable: true),
                    now = table.Column<string>(type: "jsonb", nullable: true),
                    user_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    username = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stripe_webhook_events",
                schema: "billing",
                columns: table => new
                {
                    event_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    event_type = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stripe_webhook_events", x => x.event_id);
                });

            migrationBuilder.CreateTable(
                name: "subscription_plans",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    display_name = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    stripe_price_id_monthly = table.Column<string>(type: "text", nullable: true),
                    stripe_price_id_yearly = table.Column<string>(type: "text", nullable: true),
                    stripe_product_id = table.Column<string>(type: "text", nullable: true),
                    price_monthly_usd = table.Column<int>(type: "integer", nullable: false),
                    price_yearly_usd = table.Column<int>(type: "integer", nullable: false),
                    price_monthly_eur = table.Column<int>(type: "integer", nullable: true),
                    price_yearly_eur = table.Column<int>(type: "integer", nullable: true),
                    price_monthly_gbp = table.Column<int>(type: "integer", nullable: true),
                    price_yearly_gbp = table.Column<int>(type: "integer", nullable: true),
                    price_monthly_brl = table.Column<int>(type: "integer", nullable: true),
                    price_yearly_brl = table.Column<int>(type: "integer", nullable: true),
                    max_projects = table.Column<int>(type: "integer", nullable: false),
                    max_users = table.Column<int>(type: "integer", nullable: false),
                    max_storage_gb = table.Column<int>(type: "integer", nullable: false),
                    max_ai_credits_monthly = table.Column<int>(type: "integer", nullable: false),
                    ai_features_enabled = table.Column<List<string>>(type: "text[]", nullable: false),
                    features = table.Column<string>(type: "jsonb", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subscription_plans", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customer_subscriptions",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    organization_id = table.Column<int>(type: "integer", nullable: false),
                    plan_id = table.Column<int>(type: "integer", nullable: true),
                    billing_user_id = table.Column<int>(type: "integer", nullable: true),
                    billing_email = table.Column<string>(type: "text", nullable: true),
                    stripe_customer_id = table.Column<string>(type: "text", nullable: true),
                    stripe_subscription_id = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    current_period_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    current_period_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancel_at_period_end = table.Column<bool>(type: "boolean", nullable: false),
                    canceled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    trial_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    trial_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    scheduled_plan_name = table.Column<string>(type: "text", nullable: true),
                    scheduled_billing_cycle = table.Column<string>(type: "text", nullable: true),
                    scheduled_change_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_stripe_event_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_subscriptions", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_subscriptions_subscription_plans_plan_id",
                        column: x => x.plan_id,
                        principalSchema: "billing",
                        principalTable: "subscription_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "billing_history",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    subscription_id = table.Column<int>(type: "integer", nullable: false),
                    stripe_invoice_id = table.Column<string>(type: "text", nullable: true),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    invoice_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    invoice_url = table.Column<string>(type: "text", nullable: true),
                    invoice_pdf = table.Column<string>(type: "text", nullable: true),
                    description = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_billing_history_customer_subscriptions_subscription_id",
                        column: x => x.subscription_id,
                        principalSchema: "billing",
                        principalTable: "customer_subscriptions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_operation_id",
                schema: "billing",
                table: "audit_logs",
                column: "operation_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_table_name_entity_id",
                schema: "billing",
                table: "audit_logs",
                columns: new[] { "table_name", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_history_stripe_invoice_id",
                schema: "billing",
                table: "billing_history",
                column: "stripe_invoice_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_history_subscription_id",
                schema: "billing",
                table: "billing_history",
                column: "subscription_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_subscriptions_organization_id",
                schema: "billing",
                table: "customer_subscriptions",
                column: "organization_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_subscriptions_plan_id",
                schema: "billing",
                table: "customer_subscriptions",
                column: "plan_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_subscriptions_stripe_customer_id",
                schema: "billing",
                table: "customer_subscriptions",
                column: "stripe_customer_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_subscriptions_stripe_subscription_id",
                schema: "billing",
                table: "customer_subscriptions",
                column: "stripe_subscription_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_subscription_plans_name",
                schema: "billing",
                table: "subscription_plans",
                column: "name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_logs",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "billing_history",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "stripe_webhook_events",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "customer_subscriptions",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "subscription_plans",
                schema: "billing");

            migrationBuilder.DropSequence(
                name: "EntityFrameworkHiLoSequence",
                schema: "billing");
        }
    }
}
