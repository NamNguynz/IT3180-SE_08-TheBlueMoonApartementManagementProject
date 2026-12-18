using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BlueMoonApartementManagementConsole.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOnlinePayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payment_intents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Reference = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    HouseholdId = table.Column<int>(type: "integer", nullable: false),
                    BillingPeriodId = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TransferContent = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedById = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PaymentId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_intents", x => x.Id);
                    table.CheckConstraint("ck_payment_intents_amount", "\"Amount\" > 0");
                    table.CheckConstraint("ck_payment_intents_expires", "\"ExpiresAt\" > \"CreatedAt\"");
                    table.CheckConstraint("ck_payment_intents_status", "\"Status\" IN ('ChoThanhToan','DaThanhToan','HetHan','Huy')");
                    table.ForeignKey(
                        name: "FK_payment_intents_billing_periods_BillingPeriodId",
                        column: x => x.BillingPeriodId,
                        principalTable: "billing_periods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_intents_households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_intents_payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_intents_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bank_transactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ExternalId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Gateway = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    AccountNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    TransactionDate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Content = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    TransferType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReferenceCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RawPayload = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IntentId = table.Column<int>(type: "integer", nullable: true),
                    PaymentId = table.Column<int>(type: "integer", nullable: true),
                    MatchNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReviewedById = table.Column<int>(type: "integer", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_transactions", x => x.Id);
                    table.CheckConstraint("ck_bank_transactions_amount", "\"Amount\" > 0");
                    table.CheckConstraint("ck_bank_transactions_payment", "(\"Status\" = 'DaKhop') = (\"PaymentId\" IS NOT NULL)");
                    table.CheckConstraint("ck_bank_transactions_status", "\"Status\" IN ('ChuaKhop','DaKhop','TuChoi')");
                    table.ForeignKey(
                        name: "FK_bank_transactions_payment_intents_IntentId",
                        column: x => x.IntentId,
                        principalTable: "payment_intents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bank_transactions_payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bank_transactions_users_ReviewedById",
                        column: x => x.ReviewedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bank_transactions_ExternalId",
                table: "bank_transactions",
                column: "ExternalId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bank_transactions_IntentId",
                table: "bank_transactions",
                column: "IntentId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_transactions_PaymentId",
                table: "bank_transactions",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_bank_transactions_ReviewedById",
                table: "bank_transactions",
                column: "ReviewedById");

            migrationBuilder.CreateIndex(
                name: "IX_bank_transactions_Status_ReceivedAt",
                table: "bank_transactions",
                columns: new[] { "Status", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_intents_BillingPeriodId",
                table: "payment_intents",
                column: "BillingPeriodId");

            migrationBuilder.CreateIndex(
                name: "IX_payment_intents_CreatedById",
                table: "payment_intents",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_payment_intents_HouseholdId_BillingPeriodId_Status",
                table: "payment_intents",
                columns: new[] { "HouseholdId", "BillingPeriodId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_intents_PaymentId",
                table: "payment_intents",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_payment_intents_Reference",
                table: "payment_intents",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_payment_intents_one_pending",
                table: "payment_intents",
                columns: new[] { "HouseholdId", "BillingPeriodId" },
                unique: true,
                filter: "\"Status\" = 'ChoThanhToan'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bank_transactions");

            migrationBuilder.DropTable(
                name: "payment_intents");
        }
    }
}
