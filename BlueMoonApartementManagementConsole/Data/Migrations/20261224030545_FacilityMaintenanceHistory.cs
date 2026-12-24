using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class FacilityMaintenanceHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Dữ liệu cũ: khai báo tại thời điểm chạy migration, gán cho tài khoản BQT đầu tiên
            // thay vì default 0 (sẽ vi phạm khóa ngoại) hay 0001-01-01.
            migrationBuilder.Sql("""
                ALTER TABLE "facility_items"
                    ADD COLUMN "DeclaredAt" timestamptz NOT NULL DEFAULT now(),
                    ADD COLUMN "CreatedById" integer;
                UPDATE "facility_items"
                   SET "CreatedById" = (SELECT MIN("Id") FROM "users");
                ALTER TABLE "facility_items"
                    ALTER COLUMN "CreatedById" SET NOT NULL;
                """);

            migrationBuilder.DropTable(
                name: "maintenance_tasks");

            migrationBuilder.CreateTable(
                name: "facility_maintenance_histories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    FromStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ToStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ChangedById = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_facility_maintenance_histories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_facility_maintenance_histories_facility_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "facility_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_facility_maintenance_histories_users_ChangedById",
                        column: x => x.ChangedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_facility_items_CreatedById",
                table: "facility_items",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_facility_maintenance_histories_ChangedById",
                table: "facility_maintenance_histories",
                column: "ChangedById");

            migrationBuilder.CreateIndex(
                name: "IX_facility_maintenance_histories_ItemId_ChangedAt",
                table: "facility_maintenance_histories",
                columns: new[] { "ItemId", "ChangedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_facility_items_users_CreatedById",
                table: "facility_items",
                column: "CreatedById",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                INSERT INTO "facility_maintenance_histories"
                    ("ItemId", "ToStatus", "Note", "ChangedAt", "ChangedById")
                SELECT "Id", "Status", 'Khai báo hạng mục', "DeclaredAt", "CreatedById"
                  FROM "facility_items";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_facility_items_users_CreatedById",
                table: "facility_items");

            migrationBuilder.DropTable(
                name: "facility_maintenance_histories");

            migrationBuilder.DropIndex(
                name: "IX_facility_items_CreatedById",
                table: "facility_items");

            migrationBuilder.DropColumn(
                name: "CreatedById",
                table: "facility_items");

            migrationBuilder.DropColumn(
                name: "DeclaredAt",
                table: "facility_items");

            migrationBuilder.CreateTable(
                name: "maintenance_tasks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Assignee = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_maintenance_tasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_maintenance_tasks_facility_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "facility_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_tasks_ItemId_UpdatedAt",
                table: "maintenance_tasks",
                columns: new[] { "ItemId", "UpdatedAt" });
        }
    }
}
