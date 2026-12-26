using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EScooterSharing.Modules.Rentals.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class AddRideEnd : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "end_deadline",
                schema: "rentals",
                table: "rentals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "location_verified",
                schema: "rentals",
                table: "rentals",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "lock_confirmed_at",
                schema: "rentals",
                table: "rentals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_rentals_end_deadline",
                schema: "rentals",
                table: "rentals",
                column: "end_deadline",
                filter: "status = 'ending'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_rentals_end_deadline",
                schema: "rentals",
                table: "rentals");

            migrationBuilder.DropColumn(
                name: "end_deadline",
                schema: "rentals",
                table: "rentals");

            migrationBuilder.DropColumn(
                name: "location_verified",
                schema: "rentals",
                table: "rentals");

            migrationBuilder.DropColumn(
                name: "lock_confirmed_at",
                schema: "rentals",
                table: "rentals");
        }
    }
}
