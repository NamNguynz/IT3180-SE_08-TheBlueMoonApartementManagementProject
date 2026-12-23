using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class RelaxApartmentOwnershipPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_apartment_ownerships_period",
                table: "apartment_ownerships");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apartment_ownerships_period",
                table: "apartment_ownerships",
                sql: "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_apartment_ownerships_period",
                table: "apartment_ownerships");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apartment_ownerships_period",
                table: "apartment_ownerships",
                sql: "\"ToDate\" IS NULL OR \"ToDate\" > \"FromDate\"");
        }
    }
}
