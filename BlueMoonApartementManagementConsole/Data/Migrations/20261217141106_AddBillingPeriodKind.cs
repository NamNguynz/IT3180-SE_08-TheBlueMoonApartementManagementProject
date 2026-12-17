using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingPeriodKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_billing_periods_Year_Month",
                table: "billing_periods");

            // Mọi kỳ đã lập trước đó là kỳ phí chung cư
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "billing_periods",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "PhiChungCu");

            migrationBuilder.CreateIndex(
                name: "IX_billing_periods_Year_Month_Kind",
                table: "billing_periods",
                columns: new[] { "Year", "Month", "Kind" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_periods_kind",
                table: "billing_periods",
                sql: "\"Kind\" IN ('PhiChungCu','ThuHo')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_billing_periods_Year_Month_Kind",
                table: "billing_periods");

            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_periods_kind",
                table: "billing_periods");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "billing_periods");

            migrationBuilder.CreateIndex(
                name: "IX_billing_periods_Year_Month",
                table: "billing_periods",
                columns: new[] { "Year", "Month" },
                unique: true);
        }
    }
}
