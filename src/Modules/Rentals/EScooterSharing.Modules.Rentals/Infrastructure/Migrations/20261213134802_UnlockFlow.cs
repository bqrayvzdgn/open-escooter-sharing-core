using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EScooterSharing.Modules.Rentals.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class UnlockFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "compensated_at",
                schema: "rentals",
                table: "rentals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "started_at",
                schema: "rentals",
                table: "rentals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "rental_events",
                schema: "rentals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rental_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rental_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_rental_events_rentals_rental_id",
                        column: x => x.rental_id,
                        principalSchema: "rentals",
                        principalTable: "rentals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rental_events_rental_id",
                schema: "rentals",
                table: "rental_events",
                column: "rental_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rental_events",
                schema: "rentals");

            migrationBuilder.DropColumn(
                name: "compensated_at",
                schema: "rentals",
                table: "rentals");

            migrationBuilder.DropColumn(
                name: "started_at",
                schema: "rentals",
                table: "rentals");
        }
    }
}
