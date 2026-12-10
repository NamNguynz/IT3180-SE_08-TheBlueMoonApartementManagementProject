using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class ResidentAccountLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "UserId",
                table: "residents",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "resident_claims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    ResidentId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ProposedFullName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ProposedDateOfBirth = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedById = table.Column<int>(type: "integer", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resident_claims", x => x.Id);
                    table.CheckConstraint("ck_resident_claims_kind", "\"Kind\" IN ('LienKet','TaoMoi')");
                    table.CheckConstraint("ck_resident_claims_status", "\"Status\" IN ('ChoDuyet','ChapNhan','TuChoi')");
                    table.ForeignKey(
                        name: "FK_resident_claims_residents_ResidentId",
                        column: x => x.ResidentId,
                        principalTable: "residents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_resident_claims_users_ReviewedById",
                        column: x => x.ReviewedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_resident_claims_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_residents_UserId",
                table: "residents",
                column: "UserId",
                unique: true,
                filter: "\"UserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_resident_claims_ResidentId",
                table: "resident_claims",
                column: "ResidentId");

            migrationBuilder.CreateIndex(
                name: "IX_resident_claims_ReviewedById",
                table: "resident_claims",
                column: "ReviewedById");

            migrationBuilder.CreateIndex(
                name: "IX_resident_claims_UserId",
                table: "resident_claims",
                column: "UserId",
                unique: true,
                filter: "\"Status\" = 'ChoDuyet'");

            migrationBuilder.AddForeignKey(
                name: "FK_residents_users_UserId",
                table: "residents",
                column: "UserId",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_residents_users_UserId",
                table: "residents");

            migrationBuilder.DropTable(
                name: "resident_claims");

            migrationBuilder.DropIndex(
                name: "IX_residents_UserId",
                table: "residents");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "residents");
        }
    }
}
