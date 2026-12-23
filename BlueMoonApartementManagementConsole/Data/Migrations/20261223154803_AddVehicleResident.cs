using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVehicleResident : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ResidentId",
                table: "vehicles",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_ResidentId",
                table: "vehicles",
                column: "ResidentId");

            migrationBuilder.AddForeignKey(
                name: "FK_vehicles_residents_ResidentId",
                table: "vehicles",
                column: "ResidentId",
                principalTable: "residents",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_vehicles_residents_ResidentId",
                table: "vehicles");

            migrationBuilder.DropIndex(
                name: "IX_vehicles_ResidentId",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "ResidentId",
                table: "vehicles");
        }
    }
}
