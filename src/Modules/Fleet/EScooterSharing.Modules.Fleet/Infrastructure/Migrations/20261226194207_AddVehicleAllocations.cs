using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EScooterSharing.Modules.Fleet.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class AddVehicleAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "service_status",
                schema: "fleet",
                table: "vehicles",
                type: "text",
                nullable: false,
                defaultValue: "in_service");

            migrationBuilder.CreateTable(
                name: "vehicle_allocations",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_kind = table.Column<string>(type: "text", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    phase = table.Column<string>(type: "text", nullable: false),
                    allocated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vehicle_allocations", x => x.id);
                    table.ForeignKey(
                        name: "fk_vehicle_allocations_vehicles_vehicle_id",
                        column: x => x.vehicle_id,
                        principalSchema: "fleet",
                        principalTable: "vehicles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_vehicle_allocations_open_vehicle",
                schema: "fleet",
                table: "vehicle_allocations",
                column: "vehicle_id",
                unique: true,
                filter: "released_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vehicle_allocations",
                schema: "fleet");

            migrationBuilder.DropColumn(
                name: "service_status",
                schema: "fleet",
                table: "vehicles");
        }
    }
}
