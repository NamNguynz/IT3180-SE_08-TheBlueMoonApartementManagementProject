using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUtilityPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_calculation_basis",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_fee_type",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_rate_mode",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_period_items_rate_mode",
                table: "billing_period_items");

            migrationBuilder.AddColumn<string>(
                name: "RateSource",
                table: "receivables",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Chung");

            // Dòng phải thu của kỳ đã lập theo giá theo loại căn hộ: ghi đúng nguồn giá
            migrationBuilder.Sql("""
                UPDATE receivables r
                SET "RateSource" = 'TheoLoai'
                FROM billing_period_items i
                WHERE i."Id" = r."BillingPeriodItemId" AND i."RateMode" = 'TheoLoai';
                """);

            migrationBuilder.AddColumn<int>(
                name: "ServiceProviderId",
                table: "fee_items",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "fee_apartment_rates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FeeItemId = table.Column<int>(type: "integer", nullable: false),
                    ApartmentId = table.Column<int>(type: "integer", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fee_apartment_rates", x => x.Id);
                    table.CheckConstraint("ck_fee_apartment_rates_period", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" > \"EffectiveFrom\"");
                    table.CheckConstraint("ck_fee_apartment_rates_rate", "\"Rate\" >= 0");
                    table.ForeignKey(
                        name: "FK_fee_apartment_rates_apartments_ApartmentId",
                        column: x => x.ApartmentId,
                        principalTable: "apartments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fee_apartment_rates_fee_items_FeeItemId",
                        column: x => x.FeeItemId,
                        principalTable: "fee_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fee_tier_rates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FeeItemId = table.Column<int>(type: "integer", nullable: false),
                    FromQty = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ToQty = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fee_tier_rates", x => x.Id);
                    table.CheckConstraint("ck_fee_tier_rates_period", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" > \"EffectiveFrom\"");
                    table.CheckConstraint("ck_fee_tier_rates_range", "\"FromQty\" >= 0 AND (\"ToQty\" IS NULL OR \"ToQty\" > \"FromQty\")");
                    table.CheckConstraint("ck_fee_tier_rates_rate", "\"Rate\" >= 0");
                    table.ForeignKey(
                        name: "FK_fee_tier_rates_fee_items_FeeItemId",
                        column: x => x.FeeItemId,
                        principalTable: "fee_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "service_providers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ServiceType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    BankAccount = table.Column<string>(type: "text", nullable: true),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_providers", x => x.Id);
                    table.CheckConstraint("ck_service_providers_type", "\"ServiceType\" IN ('Dien','Nuoc','Internet')");
                });

            migrationBuilder.CreateTable(
                name: "billing_period_item_tiers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillingPeriodItemId = table.Column<int>(type: "integer", nullable: false),
                    FromQty = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ToQty = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FeeTierRateId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_period_item_tiers", x => x.Id);
                    table.CheckConstraint("ck_billing_period_item_tiers_range", "\"FromQty\" >= 0 AND (\"ToQty\" IS NULL OR \"ToQty\" > \"FromQty\")");
                    table.CheckConstraint("ck_billing_period_item_tiers_rate", "\"Rate\" >= 0");
                    table.ForeignKey(
                        name: "FK_billing_period_item_tiers_billing_period_items_BillingPerio~",
                        column: x => x.BillingPeriodItemId,
                        principalTable: "billing_period_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_billing_period_item_tiers_fee_tier_rates_FeeTierRateId",
                        column: x => x.FeeTierRateId,
                        principalTable: "fee_tier_rates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_receivables_rate_source",
                table: "receivables",
                sql: "\"RateSource\" IN ('Chung','TheoLoai','BacThang','GiaRieng')");

            migrationBuilder.CreateIndex(
                name: "IX_fee_items_ServiceProviderId",
                table: "fee_items",
                column: "ServiceProviderId",
                unique: true,
                filter: "\"ServiceProviderId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_calculation_basis",
                table: "fee_items",
                sql: "\"CalculationBasis\" IN ('DienTich','NhanKhau','Ho','CoDinh','PhuongTien','ChiSo')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_fee_type",
                table: "fee_items",
                sql: "\"FeeType\" IN ('BatBuoc','TuNguyen','BaoTriRieng','ThuHo')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_meter_basis",
                table: "fee_items",
                sql: "\"CalculationBasis\" IS DISTINCT FROM 'ChiSo' OR \"FeeType\" = 'ThuHo'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_rate_mode",
                table: "fee_items",
                sql: "\"RateMode\" IN ('Chung','TheoLoai','BacThang')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_service_provider",
                table: "fee_items",
                sql: "(\"FeeType\" = 'ThuHo') = (\"ServiceProviderId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_tier_mode",
                table: "fee_items",
                sql: "\"RateMode\" <> 'BacThang' OR \"CalculationBasis\" IS NOT DISTINCT FROM 'ChiSo'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_type_mode",
                table: "fee_items",
                sql: "\"RateMode\" <> 'TheoLoai' OR \"CalculationBasis\" IS NOT DISTINCT FROM 'DienTich' OR \"FeeType\" = 'ThuHo'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_utility_fee",
                table: "fee_items",
                sql: "\"FeeType\" <> 'ThuHo' OR (\"FeeScope\" = 'Chung' AND \"FeeCycle\" = 'Thang' AND \"CalculationBasis\" IS NOT NULL AND \"CalculationBasis\" IN ('ChiSo','Ho'))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_period_items_rate_mode",
                table: "billing_period_items",
                sql: "\"RateMode\" IN ('Chung','TheoLoai','BacThang')");

            migrationBuilder.CreateIndex(
                name: "IX_billing_period_item_tiers_BillingPeriodItemId_FromQty",
                table: "billing_period_item_tiers",
                columns: new[] { "BillingPeriodItemId", "FromQty" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billing_period_item_tiers_FeeTierRateId",
                table: "billing_period_item_tiers",
                column: "FeeTierRateId");

            migrationBuilder.CreateIndex(
                name: "IX_fee_apartment_rates_ApartmentId",
                table: "fee_apartment_rates",
                column: "ApartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_fee_apartment_rates_FeeItemId_ApartmentId_EffectiveFrom",
                table: "fee_apartment_rates",
                columns: new[] { "FeeItemId", "ApartmentId", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fee_tier_rates_FeeItemId_EffectiveFrom_FromQty",
                table: "fee_tier_rates",
                columns: new[] { "FeeItemId", "EffectiveFrom", "FromQty" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_service_providers_ServiceType_Name",
                table: "service_providers",
                columns: new[] { "ServiceType", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_fee_items_service_providers_ServiceProviderId",
                table: "fee_items",
                column: "ServiceProviderId",
                principalTable: "service_providers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_fee_items_service_providers_ServiceProviderId",
                table: "fee_items");

            migrationBuilder.DropTable(
                name: "billing_period_item_tiers");

            migrationBuilder.DropTable(
                name: "fee_apartment_rates");

            migrationBuilder.DropTable(
                name: "service_providers");

            migrationBuilder.DropTable(
                name: "fee_tier_rates");

            migrationBuilder.DropCheckConstraint(
                name: "ck_receivables_rate_source",
                table: "receivables");

            migrationBuilder.DropIndex(
                name: "IX_fee_items_ServiceProviderId",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_calculation_basis",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_fee_type",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_meter_basis",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_rate_mode",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_service_provider",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_tier_mode",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_type_mode",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_items_utility_fee",
                table: "fee_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_period_items_rate_mode",
                table: "billing_period_items");

            migrationBuilder.DropColumn(
                name: "RateSource",
                table: "receivables");

            migrationBuilder.DropColumn(
                name: "ServiceProviderId",
                table: "fee_items");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_calculation_basis",
                table: "fee_items",
                sql: "\"CalculationBasis\" IN ('DienTich','NhanKhau','Ho','CoDinh','PhuongTien')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_fee_type",
                table: "fee_items",
                sql: "\"FeeType\" IN ('BatBuoc','TuNguyen','BaoTriRieng')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_items_rate_mode",
                table: "fee_items",
                sql: "\"RateMode\" IN ('Chung','TheoLoai')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_period_items_rate_mode",
                table: "billing_period_items",
                sql: "\"RateMode\" IN ('Chung','TheoLoai')");
        }
    }
}
