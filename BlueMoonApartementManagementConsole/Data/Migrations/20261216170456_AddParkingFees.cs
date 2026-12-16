using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddParkingFees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_calculation_basis",
                table: "fee_items");

            migrationBuilder.AddColumn<int>(
                name: "VehicleTypeId",
                table: "fee_items",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_fee_items_VehicleTypeId",
                table: "fee_items",
                column: "VehicleTypeId",
                unique: true,
                filter: "\"VehicleTypeId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_calculation_basis",
                table: "fee_items",
                sql: "\"CalculationBasis\" IN ('DienTich','NhanKhau','Ho','CoDinh','PhuongTien')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_vehicle_fee",
                table: "fee_items",
                sql: "\"VehicleTypeId\" IS NULL OR (\"FeeType\" = 'BatBuoc' AND \"FeeScope\" = 'Chung' AND \"FeeCycle\" = 'Thang' AND \"RateMode\" = 'Chung')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_vehicle_type",
                table: "fee_items",
                sql: "(\"CalculationBasis\" IS NOT DISTINCT FROM 'PhuongTien') = (\"VehicleTypeId\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_fee_items_vehicle_types_VehicleTypeId",
                table: "fee_items",
                column: "VehicleTypeId",
                principalTable: "vehicle_types",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_fee_items_vehicle_types_VehicleTypeId",
                table: "fee_items");

            migrationBuilder.DropIndex(
                name: "IX_fee_items_VehicleTypeId",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_calculation_basis",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_vehicle_fee",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_vehicle_type",
                table: "fee_items");

            migrationBuilder.DropColumn(
                name: "VehicleTypeId",
                table: "fee_items");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_calculation_basis",
                table: "fee_items",
                sql: "\"CalculationBasis\" IN ('DienTich','NhanKhau','Ho','CoDinh')");
        }
    }
}
