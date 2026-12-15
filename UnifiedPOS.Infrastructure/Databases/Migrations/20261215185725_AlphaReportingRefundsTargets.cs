using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaReportingRefundsTargets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement");

            migrationBuilder.AddColumn<long>(
                name: "CostCents",
                table: "Product",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UnitCostCents",
                table: "CheckoutDraftLine",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CheckoutSeconds",
                table: "CheckoutDraft",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CostCents",
                table: "CheckoutDraft",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "LineCount",
                table: "CheckoutDraft",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UncostedLineCount",
                table: "CheckoutDraft",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AlphaRefund",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegisterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleCashierId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    TaxCents = table.Column<long>(type: "bigint", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ShiftId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReceiptNumber = table.Column<long>(type: "bigint", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlphaRefund", x => x.Id);
                    table.CheckConstraint("CK_AlphaRefund_Values", "[Kind] IN ('refund','void') AND [Method] IN ('cash','card-external') AND [AmountCents] > 0 AND [TaxCents] BETWEEN 0 AND [AmountCents] AND [ReceiptNumber] > 0");
                    table.ForeignKey(
                        name: "FK_AlphaRefund_CashShift_ShiftId",
                        column: x => x.ShiftId,
                        principalTable: "CashShift",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AlphaRefund_CheckoutDraft_SaleId",
                        column: x => x.SaleId,
                        principalTable: "CheckoutDraft",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AlphaRefund_Location_StoreId_OrganizationId",
                        columns: x => new { x.StoreId, x.OrganizationId },
                        principalTable: "Location",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RegisterOnlineInterval",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegisterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSeenOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegisterOnlineInterval", x => x.Id);
                    table.CheckConstraint("CK_RegisterOnlineInterval_Range", "[LastSeenOn] >= [StartedOn]");
                    table.ForeignKey(
                        name: "FK_RegisterOnlineInterval_Register_RegisterId",
                        column: x => x.RegisterId,
                        principalTable: "Register",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RevenueTarget",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Period = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    TargetCents = table.Column<long>(type: "bigint", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RevenueTarget", x => x.Id);
                    table.CheckConstraint("CK_RevenueTarget_Values", "[Period] IN ('month','year') AND [TargetCents] BETWEEN 1 AND 10000000000 AND [Revision] > 0");
                    table.ForeignKey(
                        name: "FK_RevenueTarget_Location_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RevenueTarget_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AlphaRefundLine",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Sku = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlphaRefundLine", x => x.Id);
                    table.CheckConstraint("CK_AlphaRefundLine_Values", "[Quantity] > 0 AND [AmountCents] >= 0");
                    table.ForeignKey(
                        name: "FK_AlphaRefundLine_AlphaRefund_RefundId",
                        column: x => x.RefundId,
                        principalTable: "AlphaRefund",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AlphaRefundLine_CheckoutDraftLine_SaleLineId",
                        column: x => x.SaleLineId,
                        principalTable: "CheckoutDraftLine",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement",
                sql: "[QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','sale','refund','void') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] IN ('refund','void') AND [DraftId] IS NOT NULL AND [QuantityDelta] > 0) OR ([Reason] NOT IN ('sale','refund','void') AND [DraftId] IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Product_Cost",
                table: "Product",
                sql: "[CostCents] IS NULL OR [CostCents] BETWEEN 0 AND 10000000000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutDraftLine_Cost",
                table: "CheckoutDraftLine",
                sql: "[UnitCostCents] IS NULL OR [UnitCostCents] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutDraft_Reporting",
                table: "CheckoutDraft",
                sql: "[CostCents] >= 0 AND [UncostedLineCount] >= 0 AND [LineCount] >= [UncostedLineCount] AND ([CheckoutSeconds] IS NULL OR [CheckoutSeconds] >= 0)");

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefund_OrganizationId_CreatedOn",
                table: "AlphaRefund",
                columns: new[] { "OrganizationId", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefund_SaleId",
                table: "AlphaRefund",
                column: "SaleId");

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefund_ShiftId",
                table: "AlphaRefund",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefund_StoreId_OrganizationId",
                table: "AlphaRefund",
                columns: new[] { "StoreId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefundLine_RefundId",
                table: "AlphaRefundLine",
                column: "RefundId");

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefundLine_SaleLineId",
                table: "AlphaRefundLine",
                column: "SaleLineId");

            migrationBuilder.CreateIndex(
                name: "IX_RegisterOnlineInterval_RegisterId_LastSeenOn",
                table: "RegisterOnlineInterval",
                columns: new[] { "RegisterId", "LastSeenOn" });

            migrationBuilder.CreateIndex(
                name: "IX_RegisterOnlineInterval_StoreId_LastSeenOn",
                table: "RegisterOnlineInterval",
                columns: new[] { "StoreId", "LastSeenOn" });

            migrationBuilder.CreateIndex(
                name: "IX_RevenueTarget_OrganizationId_Period_PeriodStart_Currency",
                table: "RevenueTarget",
                columns: new[] { "OrganizationId", "Period", "PeriodStart", "Currency" },
                unique: true,
                filter: "[StoreId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RevenueTarget_OrganizationId_StoreId_Period_PeriodStart_Currency",
                table: "RevenueTarget",
                columns: new[] { "OrganizationId", "StoreId", "Period", "PeriodStart", "Currency" },
                unique: true,
                filter: "[StoreId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RevenueTarget_StoreId",
                table: "RevenueTarget",
                column: "StoreId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AlphaRefundLine");

            migrationBuilder.DropTable(
                name: "RegisterOnlineInterval");

            migrationBuilder.DropTable(
                name: "RevenueTarget");

            migrationBuilder.DropTable(
                name: "AlphaRefund");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Product_Cost",
                table: "Product");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutDraftLine_Cost",
                table: "CheckoutDraftLine");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutDraft_Reporting",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "CostCents",
                table: "Product");

            migrationBuilder.DropColumn(
                name: "UnitCostCents",
                table: "CheckoutDraftLine");

            migrationBuilder.DropColumn(
                name: "CheckoutSeconds",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "CostCents",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "LineCount",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "UncostedLineCount",
                table: "CheckoutDraft");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement",
                sql: "[QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','sale') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] <> 'sale' AND [DraftId] IS NULL))");
        }
    }
}
