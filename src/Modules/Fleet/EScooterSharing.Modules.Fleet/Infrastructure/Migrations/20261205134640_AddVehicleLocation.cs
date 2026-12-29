using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace EScooterSharing.Modules.Fleet.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class AddVehicleLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.AddColumn<int>(
                name: "battery_pct",
                schema: "fleet",
                table: "vehicles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Point>(
                name: "last_location",
                schema: "fleet",
                table: "vehicles",
                type: "geometry(Point,4326)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_vehicles_battery_pct",
                schema: "fleet",
                table: "vehicles",
                sql: "battery_pct BETWEEN 0 AND 100");

            // GET /vehicles/nearby'nin PostGIS yedeği "N metre içinde hangi müsait araçlar var?" diye sorar.
            // GiST, PostgreSQL'in mekânsal veri için kullandığı index'tir. geography dönüşümü üzerine kurulur, çünkü
            // geography üzerinde ST_DWithin yeryüzünde metre ölçer (4326'daki geometry derece
            // ölçerdi); ayrıca kısmidir: yalnızca müsait araçlar aranır.
            migrationBuilder.Sql("""
                CREATE INDEX ix_vehicles_available_location
                ON fleet.vehicles USING gist ((last_location::geography))
                WHERE vehicle_state = 'available';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX fleet.ix_vehicles_available_location;");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vehicles_battery_pct",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "battery_pct",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "last_location",
                schema: "fleet",
                table: "vehicles");

            // postgis eklentisi bilerek kurulu bırakılır: tüm veritabanına aittir ve Zones (3.1) da kullanır.
        }
    }
}
