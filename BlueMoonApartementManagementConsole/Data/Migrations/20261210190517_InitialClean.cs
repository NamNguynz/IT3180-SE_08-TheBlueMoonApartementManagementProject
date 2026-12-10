using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialClean : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_logs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: true),
                    Username = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Target = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_logs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "buildings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_buildings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Username = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    PasswordHash = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    FullName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, defaultValueSql: "''"),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ApprovedById = table.Column<int>(type: "integer", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    FailedAttempts = table.Column<int>(type: "integer", nullable: false),
                    LockedUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GrantedById = table.Column<int>(type: "integer", nullable: true),
                    MustChangePassword = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    PasswordChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SecurityStamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, defaultValueSql: "gen_random_uuid()::text")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.Id);
                    table.ForeignKey(
                        name: "FK_users_users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_users_users_GrantedById",
                        column: x => x.GrantedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "apartments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    BuildingId = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "CanHo"),
                    Floor = table.Column<int>(type: "integer", nullable: false),
                    Area = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    BedroomCount = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "DangChoThue"),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_apartments", x => x.Id);
                    table.CheckConstraint("ck_apartments_status", "\"Status\" IN ('DangChoThue','DaChoThue','DangSuaChua')");
                    table.CheckConstraint("ck_apartments_type", "\"Type\" IN ('CanHo','Kiot','Penthouse')");
                    table.ForeignKey(
                        name: "FK_apartments_buildings_BuildingId",
                        column: x => x.BuildingId,
                        principalTable: "buildings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "billing_periods",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    ChargeDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedById = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_periods", x => x.Id);
                    table.CheckConstraint("ck_billing_periods_due_date", "\"DueDate\" >= \"ChargeDate\"");
                    table.CheckConstraint("ck_billing_periods_month", "\"Month\" BETWEEN 1 AND 12");
                    table.ForeignKey(
                        name: "FK_billing_periods_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fee_items",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FeeType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FeeScope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FeeCycle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CalculationBasis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedById = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RateMode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fee_items", x => x.Id);
                    table.CheckConstraint("ck_fee_items_calculation_basis", "\"CalculationBasis\" IN ('DienTich','NhanKhau','Ho','CoDinh')");
                    table.CheckConstraint("ck_fee_items_fee_cycle", "\"FeeCycle\" IN ('MotLan','Thang','Nam')");
                    table.CheckConstraint("ck_fee_items_fee_scope", "\"FeeScope\" IN ('Chung','ChiDinh')");
                    table.CheckConstraint("ck_fee_items_fee_type", "\"FeeType\" IN ('BatBuoc','TuNguyen','BaoTriRieng')");
                    table.CheckConstraint("ck_fee_items_rate_mode", "\"RateMode\" IN ('Chung','TheoLoai')");
                    table.ForeignKey(
                        name: "FK_fee_items_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_roles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    GrantedById = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_roles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_roles_users_GrantedById",
                        column: x => x.GrantedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_user_roles_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "households",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ApartmentId = table.Column<int>(type: "integer", nullable: false),
                    HouseholdNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    HeadName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    HouseNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_households", x => x.Id);
                    table.ForeignKey(
                        name: "FK_households_apartments_ApartmentId",
                        column: x => x.ApartmentId,
                        principalTable: "apartments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fee_rates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FeeItemId = table.Column<int>(type: "integer", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fee_rates", x => x.Id);
                    table.CheckConstraint("ck_fee_rates_period", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" > \"EffectiveFrom\"");
                    table.CheckConstraint("ck_fee_rates_rate", "\"Rate\" >= 0");
                    table.ForeignKey(
                        name: "FK_fee_rates_fee_items_FeeItemId",
                        column: x => x.FeeItemId,
                        principalTable: "fee_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fee_type_rates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FeeItemId = table.Column<int>(type: "integer", nullable: false),
                    ApartmentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fee_type_rates", x => x.Id);
                    table.CheckConstraint("ck_fee_type_rates_apartment_type", "\"ApartmentType\" IN ('CanHo','Kiot','Penthouse')");
                    table.CheckConstraint("ck_fee_type_rates_period", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" > \"EffectiveFrom\"");
                    table.CheckConstraint("ck_fee_type_rates_rate", "\"Rate\" >= 0");
                    table.ForeignKey(
                        name: "FK_fee_type_rates_fee_items_FeeItemId",
                        column: x => x.FeeItemId,
                        principalTable: "fee_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "debt_reminders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillingPeriodId = table.Column<int>(type: "integer", nullable: false),
                    HouseholdId = table.Column<int>(type: "integer", nullable: false),
                    Remaining = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RemindedById = table.Column<int>(type: "integer", nullable: false),
                    RemindedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_debt_reminders", x => x.Id);
                    table.CheckConstraint("ck_debt_reminders_channel", "\"Channel\" IN ('GiayBao','DienThoai','TrucTiep','TinNhan')");
                    table.CheckConstraint("ck_debt_reminders_remaining", "\"Remaining\" > 0");
                    table.ForeignKey(
                        name: "FK_debt_reminders_billing_periods_BillingPeriodId",
                        column: x => x.BillingPeriodId,
                        principalTable: "billing_periods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_debt_reminders_households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_debt_reminders_users_RemindedById",
                        column: x => x.RemindedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillingPeriodId = table.Column<int>(type: "integer", nullable: false),
                    HouseholdId = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PayerName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProofImagePath = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    RecordedById = table.Column<int>(type: "integer", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payments", x => x.Id);
                    table.CheckConstraint("ck_payments_amount", "\"Amount\" > 0");
                    table.CheckConstraint("ck_payments_method", "\"Method\" IN ('TienMat','ChuyenKhoan')");
                    table.CheckConstraint("ck_payments_transfer_reference", "\"Method\" <> 'ChuyenKhoan' OR \"Reference\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_payments_billing_periods_BillingPeriodId",
                        column: x => x.BillingPeriodId,
                        principalTable: "billing_periods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_users_RecordedById",
                        column: x => x.RecordedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "residents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    HouseholdId = table.Column<int>(type: "integer", nullable: false),
                    FullName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Alias = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DateOfBirth = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Gender = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PlaceOfBirth = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Hometown = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Ethnicity = table.Column<string>(type: "text", nullable: true),
                    Religion = table.Column<string>(type: "text", nullable: true),
                    Occupation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Workplace = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    IdentityNumber = table.Column<string>(type: "text", nullable: true),
                    IdentityNumberHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IdentityIssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IdentityIssuePlace = table.Column<string>(type: "text", nullable: true),
                    PreviousResidence = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ResidenceStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "ThuongTru"),
                    Relationship = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Khac")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_residents", x => x.Id);
                    table.CheckConstraint("ck_residents_relationship", "\"Relationship\" IN ('ChuHo','VoChong','Con','ChaMe','AnhChiEm','OngBa','Chau','Khac')");
                    table.CheckConstraint("ck_residents_residence_status", "\"ResidenceStatus\" IN ('ThuongTru','TamTru','TamVang','DaChuyenDi')");
                    table.ForeignKey(
                        name: "FK_residents_households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "billing_period_items",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillingPeriodId = table.Column<int>(type: "integer", nullable: false),
                    FeeItemId = table.Column<int>(type: "integer", nullable: false),
                    RateMode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FeeRateId = table.Column<int>(type: "integer", nullable: true),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_period_items", x => x.Id);
                    table.CheckConstraint("ck_billing_period_items_rate", "\"Rate\" >= 0");
                    table.CheckConstraint("ck_billing_period_items_rate_mode", "\"RateMode\" IN ('Chung','TheoLoai')");
                    table.ForeignKey(
                        name: "FK_billing_period_items_billing_periods_BillingPeriodId",
                        column: x => x.BillingPeriodId,
                        principalTable: "billing_periods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_billing_period_items_fee_items_FeeItemId",
                        column: x => x.FeeItemId,
                        principalTable: "fee_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_billing_period_items_fee_rates_FeeRateId",
                        column: x => x.FeeRateId,
                        principalTable: "fee_rates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "resident_changes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    HouseholdId = table.Column<int>(type: "integer", nullable: false),
                    ResidentId = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Place = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedById = table.Column<int>(type: "integer", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resident_changes", x => x.Id);
                    table.CheckConstraint("ck_resident_changes_period", "\"ToDate\" IS NULL OR \"ToDate\" > \"FromDate\"");
                    table.CheckConstraint("ck_resident_changes_type", "\"Type\" IN ('ChuyenDen','TamTru','TamVang','TroVe','ChuyenDi')");
                    table.ForeignKey(
                        name: "FK_resident_changes_households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_resident_changes_residents_ResidentId",
                        column: x => x.ResidentId,
                        principalTable: "residents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_resident_changes_users_RecordedById",
                        column: x => x.RecordedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "billing_period_item_type_rates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillingPeriodItemId = table.Column<int>(type: "integer", nullable: false),
                    ApartmentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FeeTypeRateId = table.Column<int>(type: "integer", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_period_item_type_rates", x => x.Id);
                    table.CheckConstraint("ck_bp_item_type_rates_apartment_type", "\"ApartmentType\" IN ('CanHo','Kiot','Penthouse')");
                    table.CheckConstraint("ck_bp_item_type_rates_rate", "\"Rate\" >= 0");
                    table.ForeignKey(
                        name: "FK_billing_period_item_type_rates_billing_period_items_Billing~",
                        column: x => x.BillingPeriodItemId,
                        principalTable: "billing_period_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_billing_period_item_type_rates_fee_type_rates_FeeTypeRateId",
                        column: x => x.FeeTypeRateId,
                        principalTable: "fee_type_rates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receivables",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BillingPeriodItemId = table.Column<int>(type: "integer", nullable: false),
                    HouseholdId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receivables", x => x.Id);
                    table.CheckConstraint("ck_receivables_amount", "\"Amount\" >= 0");
                    table.CheckConstraint("ck_receivables_quantity", "\"Quantity\" > 0");
                    table.CheckConstraint("ck_receivables_rate", "\"Rate\" >= 0");
                    table.ForeignKey(
                        name: "FK_receivables_billing_period_items_BillingPeriodItemId",
                        column: x => x.BillingPeriodItemId,
                        principalTable: "billing_period_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_receivables_households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_apartments_BuildingId",
                table: "apartments",
                column: "BuildingId");

            migrationBuilder.CreateIndex(
                name: "IX_apartments_Code",
                table: "apartments",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_OccurredAt",
                table: "audit_logs",
                column: "OccurredAt");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_Username",
                table: "audit_logs",
                column: "Username");

            migrationBuilder.CreateIndex(
                name: "IX_billing_period_item_type_rates_BillingPeriodItemId_Apartmen~",
                table: "billing_period_item_type_rates",
                columns: new[] { "BillingPeriodItemId", "ApartmentType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billing_period_item_type_rates_FeeTypeRateId",
                table: "billing_period_item_type_rates",
                column: "FeeTypeRateId");

            migrationBuilder.CreateIndex(
                name: "IX_billing_period_items_BillingPeriodId_FeeItemId",
                table: "billing_period_items",
                columns: new[] { "BillingPeriodId", "FeeItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billing_period_items_FeeItemId",
                table: "billing_period_items",
                column: "FeeItemId");

            migrationBuilder.CreateIndex(
                name: "IX_billing_period_items_FeeRateId",
                table: "billing_period_items",
                column: "FeeRateId");

            migrationBuilder.CreateIndex(
                name: "IX_billing_periods_CreatedById",
                table: "billing_periods",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_billing_periods_Year_Month",
                table: "billing_periods",
                columns: new[] { "Year", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_buildings_Name",
                table: "buildings",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_debt_reminders_BillingPeriodId_HouseholdId",
                table: "debt_reminders",
                columns: new[] { "BillingPeriodId", "HouseholdId" });

            migrationBuilder.CreateIndex(
                name: "IX_debt_reminders_HouseholdId",
                table: "debt_reminders",
                column: "HouseholdId");

            migrationBuilder.CreateIndex(
                name: "IX_debt_reminders_RemindedById",
                table: "debt_reminders",
                column: "RemindedById");

            migrationBuilder.CreateIndex(
                name: "IX_fee_items_Code",
                table: "fee_items",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fee_items_CreatedById",
                table: "fee_items",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_fee_rates_FeeItemId_EffectiveFrom",
                table: "fee_rates",
                columns: new[] { "FeeItemId", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fee_type_rates_FeeItemId_ApartmentType_EffectiveFrom",
                table: "fee_type_rates",
                columns: new[] { "FeeItemId", "ApartmentType", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_households_ApartmentId",
                table: "households",
                column: "ApartmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_households_HouseholdNumber",
                table: "households",
                column: "HouseholdNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_BillingPeriodId_HouseholdId",
                table: "payments",
                columns: new[] { "BillingPeriodId", "HouseholdId" });

            migrationBuilder.CreateIndex(
                name: "IX_payments_HouseholdId",
                table: "payments",
                column: "HouseholdId");

            migrationBuilder.CreateIndex(
                name: "IX_payments_RecordedById",
                table: "payments",
                column: "RecordedById");

            migrationBuilder.CreateIndex(
                name: "IX_receivables_BillingPeriodItemId_HouseholdId",
                table: "receivables",
                columns: new[] { "BillingPeriodItemId", "HouseholdId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receivables_HouseholdId",
                table: "receivables",
                column: "HouseholdId");

            migrationBuilder.CreateIndex(
                name: "IX_resident_changes_HouseholdId_FromDate",
                table: "resident_changes",
                columns: new[] { "HouseholdId", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_resident_changes_RecordedById",
                table: "resident_changes",
                column: "RecordedById");

            migrationBuilder.CreateIndex(
                name: "IX_resident_changes_ResidentId",
                table: "resident_changes",
                column: "ResidentId");

            migrationBuilder.CreateIndex(
                name: "IX_residents_HouseholdId",
                table: "residents",
                column: "HouseholdId");

            migrationBuilder.CreateIndex(
                name: "IX_residents_IdentityNumberHash",
                table: "residents",
                column: "IdentityNumberHash",
                unique: true,
                filter: "\"IdentityNumberHash\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_GrantedById",
                table: "user_roles",
                column: "GrantedById");

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_UserId_Role",
                table: "user_roles",
                columns: new[] { "UserId", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_users_ApprovedById",
                table: "users",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_users_GrantedById",
                table: "users",
                column: "GrantedById");

            migrationBuilder.CreateIndex(
                name: "IX_users_Username",
                table: "users",
                column: "Username",
                unique: true);

            // Trigger bất biến của nhật ký không nằm trong model nên phải giữ tay khi squash migration.
            migrationBuilder.Sql(@"
                CREATE OR REPLACE FUNCTION audit_logs_block_change() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_logs là append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER audit_logs_no_update_delete
                BEFORE UPDATE OR DELETE ON audit_logs
                FOR EACH ROW EXECUTE FUNCTION audit_logs_block_change();
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                DROP TRIGGER IF EXISTS audit_logs_no_update_delete ON audit_logs;
                DROP FUNCTION IF EXISTS audit_logs_block_change();
            ");

            migrationBuilder.DropTable(
                name: "audit_logs");

            migrationBuilder.DropTable(
                name: "billing_period_item_type_rates");

            migrationBuilder.DropTable(
                name: "debt_reminders");

            migrationBuilder.DropTable(
                name: "payments");

            migrationBuilder.DropTable(
                name: "receivables");

            migrationBuilder.DropTable(
                name: "resident_changes");

            migrationBuilder.DropTable(
                name: "user_roles");

            migrationBuilder.DropTable(
                name: "fee_type_rates");

            migrationBuilder.DropTable(
                name: "billing_period_items");

            migrationBuilder.DropTable(
                name: "residents");

            migrationBuilder.DropTable(
                name: "billing_periods");

            migrationBuilder.DropTable(
                name: "fee_rates");

            migrationBuilder.DropTable(
                name: "households");

            migrationBuilder.DropTable(
                name: "fee_items");

            migrationBuilder.DropTable(
                name: "apartments");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "buildings");
        }
    }
}
