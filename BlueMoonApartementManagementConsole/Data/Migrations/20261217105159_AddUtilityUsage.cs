using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUtilityUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utility_usages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    HouseholdId = table.Column<int>(type: "integer", nullable: false),
                    ServiceProviderId = table.Column<int>(type: "integer", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    PreviousReading = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    CurrentReading = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedById = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utility_usages", x => x.Id);
                    table.CheckConstraint("ck_utility_usages_month", "\"Month\" BETWEEN 1 AND 12");
                    table.CheckConstraint("ck_utility_usages_reading", "\"PreviousReading\" >= 0 AND \"CurrentReading\" >= \"PreviousReading\"");
                    table.ForeignKey(
                        name: "FK_utility_usages_households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utility_usages_service_providers_ServiceProviderId",
                        column: x => x.ServiceProviderId,
                        principalTable: "service_providers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utility_usages_users_RecordedById",
                        column: x => x.RecordedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utility_usages_HouseholdId_ServiceProviderId_Year_Month",
                table: "utility_usages",
                columns: new[] { "HouseholdId", "ServiceProviderId", "Year", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utility_usages_RecordedById",
                table: "utility_usages",
                column: "RecordedById");

            migrationBuilder.CreateIndex(
                name: "IX_utility_usages_ServiceProviderId_Year_Month",
                table: "utility_usages",
                columns: new[] { "ServiceProviderId", "Year", "Month" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utility_usages");
        }
    }
}
