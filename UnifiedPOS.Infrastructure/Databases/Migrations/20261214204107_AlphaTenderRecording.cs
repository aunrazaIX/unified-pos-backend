using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaTenderRecording : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ChangeDueCents",
                table: "CheckoutDraft",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                table: "CheckoutDraft",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "not-processed");

            migrationBuilder.CreateTable(
                name: "CheckoutTender",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CheckoutDraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    CashReceivedCents = table.Column<long>(type: "bigint", nullable: true),
                    ChangeCents = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutTender", x => x.Id);
                    table.CheckConstraint("CK_CheckoutTender_Values", "[Method] IN ('cash','card-external') AND [Sequence] BETWEEN 0 AND 9 AND [AmountCents] BETWEEN 1 AND 10000000000 AND [ChangeCents] >= 0 AND (([Method] = 'cash' AND [CashReceivedCents] = [AmountCents] + [ChangeCents]) OR ([Method] = 'card-external' AND [CashReceivedCents] IS NULL AND [ChangeCents] = 0))");
                    table.ForeignKey(
                        name: "FK_CheckoutTender_CheckoutDraft_CheckoutDraftId",
                        column: x => x.CheckoutDraftId,
                        principalTable: "CheckoutDraft",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutDraft_Payment",
                table: "CheckoutDraft",
                sql: "[PaymentStatus] IN ('not-processed','recorded-externally') AND [ChangeDueCents] BETWEEN 0 AND 10000000000");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutTender_CheckoutDraftId_Sequence",
                table: "CheckoutTender",
                columns: new[] { "CheckoutDraftId", "Sequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CheckoutTender");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutDraft_Payment",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "ChangeDueCents",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "CheckoutDraft");
        }
    }
}
