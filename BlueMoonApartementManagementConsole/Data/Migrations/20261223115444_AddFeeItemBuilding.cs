using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFeeItemBuilding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BuildingId",
                table: "fee_items",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_fee_items_BuildingId",
                table: "fee_items",
                column: "BuildingId");

            migrationBuilder.AddForeignKey(
                name: "FK_fee_items_buildings_BuildingId",
                table: "fee_items",
                column: "BuildingId",
                principalTable: "buildings",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_fee_items_buildings_BuildingId",
                table: "fee_items");

            migrationBuilder.DropIndex(
                name: "IX_fee_items_BuildingId",
                table: "fee_items");

            migrationBuilder.DropColumn(
                name: "BuildingId",
                table: "fee_items");
        }
    }
}
