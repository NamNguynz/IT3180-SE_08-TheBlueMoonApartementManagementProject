using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class ResidentClaimSelfDeclaration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "ResidentId",
                table: "resident_claims",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<int>(
                name: "HouseholdId",
                table: "resident_claims",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposedGender",
                table: "resident_claims",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProposedRelationship",
                table: "resident_claims",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_resident_claims_HouseholdId",
                table: "resident_claims",
                column: "HouseholdId");

            migrationBuilder.AddForeignKey(
                name: "FK_resident_claims_households_HouseholdId",
                table: "resident_claims",
                column: "HouseholdId",
                principalTable: "households",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_resident_claims_households_HouseholdId",
                table: "resident_claims");

            migrationBuilder.DropIndex(
                name: "IX_resident_claims_HouseholdId",
                table: "resident_claims");

            migrationBuilder.DropColumn(
                name: "HouseholdId",
                table: "resident_claims");

            migrationBuilder.DropColumn(
                name: "ProposedGender",
                table: "resident_claims");

            migrationBuilder.DropColumn(
                name: "ProposedRelationship",
                table: "resident_claims");

            migrationBuilder.AlterColumn<int>(
                name: "ResidentId",
                table: "resident_claims",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
