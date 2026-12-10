using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class ResidentRelationship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Relationship",
                table: "residents",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Khac");

            migrationBuilder.AddCheckConstraint(
                name: "ck_residents_relationship",
                table: "residents",
                sql: "\"Relationship\" IN ('ChuHo','VoChong','Con','ChaMe','AnhChiEm','OngBa','Chau','Khac')");

            // Backfill: nhân khẩu trùng họ tên chủ hộ (không phân biệt hoa thường, bỏ khoảng trắng đầu cuối)
            // được đánh dấu là chủ hộ; mỗi hộ chỉ lấy một người (Id nhỏ nhất) để không tạo hai chủ hộ.
            migrationBuilder.Sql("""
                WITH matched AS (
                    SELECT r."Id",
                           ROW_NUMBER() OVER (PARTITION BY r."HouseholdId" ORDER BY r."Id") AS rn
                    FROM residents r
                    INNER JOIN households h ON h."Id" = r."HouseholdId"
                    WHERE lower(btrim(r."FullName")) = lower(btrim(h."HeadName"))
                )
                UPDATE residents r
                SET "Relationship" = 'ChuHo'
                FROM matched m
                WHERE r."Id" = m."Id" AND m.rn = 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_residents_relationship",
                table: "residents");

            migrationBuilder.DropColumn(
                name: "Relationship",
                table: "residents");
        }
    }
}
