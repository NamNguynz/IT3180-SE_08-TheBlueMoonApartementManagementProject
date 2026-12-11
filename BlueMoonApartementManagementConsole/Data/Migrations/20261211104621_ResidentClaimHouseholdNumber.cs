using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class ResidentClaimHouseholdNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProposedHouseholdNumber",
                table: "resident_claims",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            // Điền số hộ khẩu cho yêu cầu cũ từ hộ đã liên kết (HouseholdId hoặc hộ của nhân khẩu).
            migrationBuilder.Sql("""
                UPDATE resident_claims c
                SET "ProposedHouseholdNumber" = h."HouseholdNumber"
                FROM households h
                WHERE h."Id" = COALESCE(c."HouseholdId",
                    (SELECT r."HouseholdId" FROM residents r WHERE r."Id" = c."ResidentId"));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProposedHouseholdNumber",
                table: "resident_claims");
        }
    }
}
