using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaShiftsAndReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReceiptFooter",
                table: "Location",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "ReceiptSettingsRevision",
                table: "Location",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<bool>(
                name: "ShowTaxBreakdown",
                table: "Location",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<long>(
                name: "ReceiptNumber",
                table: "CheckoutDraft",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ShiftId",
                table: "CheckoutDraft",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CashShift",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegisterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    OpenedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OpenedByName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    OpeningFloatCents = table.Column<long>(type: "bigint", nullable: false),
                    PayInsCents = table.Column<long>(type: "bigint", nullable: false),
                    PayOutsCents = table.Column<long>(type: "bigint", nullable: false),
                    DropsCents = table.Column<long>(type: "bigint", nullable: false),
                    ClosedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClosedByName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CashSalesCents = table.Column<long>(type: "bigint", nullable: true),
                    SalesCount = table.Column<int>(type: "int", nullable: true),
                    ExpectedCashCents = table.Column<long>(type: "bigint", nullable: true),
                    CountedCashCents = table.Column<long>(type: "bigint", nullable: true),
                    VarianceCents = table.Column<long>(type: "bigint", nullable: true),
                    CloseNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashShift", x => x.Id);
                    table.CheckConstraint("CK_CashShift_Values", "[Revision] > 0 AND [OpeningFloatCents] BETWEEN 0 AND 10000000000 AND [PayInsCents] >= 0 AND [PayOutsCents] >= 0 AND [DropsCents] >= 0 AND (([ClosedOn] IS NULL AND [ClosedBy] IS NULL AND [CountedCashCents] IS NULL AND [ExpectedCashCents] IS NULL AND [VarianceCents] IS NULL) OR ([ClosedOn] IS NOT NULL AND [ClosedBy] IS NOT NULL AND [CountedCashCents] >= 0 AND [ExpectedCashCents] IS NOT NULL AND [VarianceCents] = [CountedCashCents] - [ExpectedCashCents]))");
                    table.ForeignKey(
                        name: "FK_CashShift_Location_StoreId_OrganizationId",
                        columns: x => new { x.StoreId, x.OrganizationId },
                        principalTable: "Location",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashShift_Register_RegisterId_StoreId",
                        columns: x => new { x.RegisterId, x.StoreId },
                        principalTable: "Register",
                        principalColumns: new[] { "Id", "LocationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashShift_User_OpenedBy",
                        column: x => x.OpenedBy,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StoreDayClose",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TimeZoneId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    WindowStartUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    WindowEndUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ClosedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClosedByName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ShiftCount = table.Column<int>(type: "int", nullable: false),
                    ShiftVarianceCents = table.Column<long>(type: "bigint", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreDayClose", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoreDayClose_Location_StoreId_OrganizationId",
                        columns: x => new { x.StoreId, x.OrganizationId },
                        principalTable: "Location",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StoreReceiptCounter",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LastNumber = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreReceiptCounter", x => x.Id);
                    table.CheckConstraint("CK_StoreReceiptCounter_Values", "[LastNumber] >= 0");
                    table.ForeignKey(
                        name: "FK_StoreReceiptCounter_Location_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CashMovement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShiftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashMovement", x => x.Id);
                    table.CheckConstraint("CK_CashMovement_Values", "[Type] IN ('pay-in','pay-out','drop') AND [AmountCents] BETWEEN 1 AND 10000000000 AND LEN([Reason]) > 0");
                    table.ForeignKey(
                        name: "FK_CashMovement_CashShift_ShiftId",
                        column: x => x.ShiftId,
                        principalTable: "CashShift",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StoreDayCloseTotal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DayCloseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    SalesCount = table.Column<int>(type: "int", nullable: false),
                    TotalCents = table.Column<long>(type: "bigint", nullable: false),
                    TaxCents = table.Column<long>(type: "bigint", nullable: false),
                    CashCents = table.Column<long>(type: "bigint", nullable: false),
                    CardCents = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreDayCloseTotal", x => x.Id);
                    table.CheckConstraint("CK_StoreDayCloseTotal_Values", "[SalesCount] >= 0 AND [TotalCents] >= 0 AND [TaxCents] >= 0 AND [CashCents] >= 0 AND [CardCents] >= 0");
                    table.ForeignKey(
                        name: "FK_StoreDayCloseTotal_StoreDayClose_DayCloseId",
                        column: x => x.DayCloseId,
                        principalTable: "StoreDayClose",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_OrganizationId_CompletedOn",
                table: "CheckoutDraft",
                columns: new[] { "OrganizationId", "CompletedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_ShiftId",
                table: "CheckoutDraft",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_StoreId_ReceiptNumber",
                table: "CheckoutDraft",
                columns: new[] { "StoreId", "ReceiptNumber" },
                unique: true,
                filter: "[ReceiptNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CashMovement_ShiftId_CreatedOn",
                table: "CashMovement",
                columns: new[] { "ShiftId", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_CashShift_OpenedBy",
                table: "CashShift",
                column: "OpenedBy");

            migrationBuilder.CreateIndex(
                name: "IX_CashShift_OpenRegister",
                table: "CashShift",
                column: "RegisterId",
                unique: true,
                filter: "[ClosedOn] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CashShift_RegisterId_StoreId",
                table: "CashShift",
                columns: new[] { "RegisterId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_CashShift_StoreId_CreatedOn",
                table: "CashShift",
                columns: new[] { "StoreId", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_CashShift_StoreId_OrganizationId",
                table: "CashShift",
                columns: new[] { "StoreId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreDayClose_StoreId_BusinessDate",
                table: "StoreDayClose",
                columns: new[] { "StoreId", "BusinessDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StoreDayClose_StoreId_OrganizationId",
                table: "StoreDayClose",
                columns: new[] { "StoreId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreDayCloseTotal_DayCloseId_Currency",
                table: "StoreDayCloseTotal",
                columns: new[] { "DayCloseId", "Currency" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StoreReceiptCounter_StoreId",
                table: "StoreReceiptCounter",
                column: "StoreId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CheckoutDraft_CashShift_ShiftId",
                table: "CheckoutDraft",
                column: "ShiftId",
                principalTable: "CashShift",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CheckoutDraft_CashShift_ShiftId",
                table: "CheckoutDraft");

            migrationBuilder.DropTable(
                name: "CashMovement");

            migrationBuilder.DropTable(
                name: "StoreDayCloseTotal");

            migrationBuilder.DropTable(
                name: "StoreReceiptCounter");

            migrationBuilder.DropTable(
                name: "CashShift");

            migrationBuilder.DropTable(
                name: "StoreDayClose");

            migrationBuilder.DropIndex(
                name: "IX_CheckoutDraft_OrganizationId_CompletedOn",
                table: "CheckoutDraft");

            migrationBuilder.DropIndex(
                name: "IX_CheckoutDraft_ShiftId",
                table: "CheckoutDraft");

            migrationBuilder.DropIndex(
                name: "IX_CheckoutDraft_StoreId_ReceiptNumber",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "ReceiptFooter",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "ReceiptSettingsRevision",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "ShowTaxBreakdown",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "ReceiptNumber",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "ShiftId",
                table: "CheckoutDraft");
        }
    }
}
