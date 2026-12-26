using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EScooterSharing.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class AddCapture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "tax_rate_bps",
                schema: "billing",
                table: "pricing_plans",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "amount_minor",
                schema: "billing",
                table: "payments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "capture_attempts",
                schema: "billing",
                table: "payments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "captured_minor",
                schema: "billing",
                table: "payments",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "debt_minor",
                schema: "billing",
                table: "payments",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "next_capture_at",
                schema: "billing",
                table: "payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "tax_minor",
                schema: "billing",
                table: "payments",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_payments_debtor",
                schema: "billing",
                table: "payments",
                column: "user_id",
                filter: "debt_minor > 0");

            migrationBuilder.CreateIndex(
                name: "ix_payments_next_capture_at",
                schema: "billing",
                table: "payments",
                column: "next_capture_at",
                filter: "status = 'capture_pending'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_payments_debtor",
                schema: "billing",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "ix_payments_next_capture_at",
                schema: "billing",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "tax_rate_bps",
                schema: "billing",
                table: "pricing_plans");

            migrationBuilder.DropColumn(
                name: "amount_minor",
                schema: "billing",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "capture_attempts",
                schema: "billing",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "captured_minor",
                schema: "billing",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "debt_minor",
                schema: "billing",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "next_capture_at",
                schema: "billing",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "tax_minor",
                schema: "billing",
                table: "payments");
        }
    }
}
