using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EScooterSharing.Modules.Fleet.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class AddVehicleDeviceFix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_locked",
                schema: "fleet",
                table: "vehicles",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "last_accuracy_m",
                schema: "fleet",
                table: "vehicles",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "last_epoch",
                schema: "fleet",
                table: "vehicles",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "last_seq",
                schema: "fleet",
                table: "vehicles",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_locked",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "last_accuracy_m",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "last_epoch",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "last_seq",
                schema: "fleet",
                table: "vehicles");
        }
    }
}
