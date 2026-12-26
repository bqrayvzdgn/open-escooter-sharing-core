using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EScooterSharing.Modules.Rentals.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class DropOpenVehicleIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_rentals_open_vehicle",
                schema: "rentals",
                table: "rentals");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ux_rentals_open_vehicle",
                schema: "rentals",
                table: "rentals",
                column: "vehicle_id",
                unique: true,
                filter: "status IN ('payment_pending', 'reserved', 'unlock_pending', 'active', 'ending')");
        }
    }
}
