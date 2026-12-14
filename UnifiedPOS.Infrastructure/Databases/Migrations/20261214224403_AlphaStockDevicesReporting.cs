using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaStockDevicesReporting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReorderLevel",
                table: "StoreStock",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CardTerminalLabel",
                table: "Register",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastSeenAt",
                table: "Register",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptPrinter",
                table: "Register",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Scanner",
                table: "Register",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "Latitude",
                table: "Location",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Longitude",
                table: "Location",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StockMovement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityDelta = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    ResultingOnHand = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockMovement", x => x.Id);
                    table.CheckConstraint("CK_StockMovement_Values", "[QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','sale') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] <> 'sale' AND [DraftId] IS NULL))");
                    table.ForeignKey(
                        name: "FK_StockMovement_CheckoutDraft_DraftId",
                        column: x => x.DraftId,
                        principalTable: "CheckoutDraft",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_Location_StoreId_OrganizationId",
                        columns: x => new { x.StoreId, x.OrganizationId },
                        principalTable: "Location",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_StoreStock_ReorderLevel",
                table: "StoreStock",
                sql: "[ReorderLevel] BETWEEN 0 AND 1000000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Location_Coordinates",
                table: "Location",
                sql: "([Latitude] IS NULL AND [Longitude] IS NULL) OR ([Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180)");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_DraftId",
                table: "StockMovement",
                column: "DraftId");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_ProductId",
                table: "StockMovement",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_StoreId_OrganizationId",
                table: "StockMovement",
                columns: new[] { "StoreId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_StoreId_ProductId_CreatedOn",
                table: "StockMovement",
                columns: new[] { "StoreId", "ProductId", "CreatedOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StockMovement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StoreStock_ReorderLevel",
                table: "StoreStock");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Location_Coordinates",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "ReorderLevel",
                table: "StoreStock");

            migrationBuilder.DropColumn(
                name: "CardTerminalLabel",
                table: "Register");

            migrationBuilder.DropColumn(
                name: "LastSeenAt",
                table: "Register");

            migrationBuilder.DropColumn(
                name: "ReceiptPrinter",
                table: "Register");

            migrationBuilder.DropColumn(
                name: "Scanner",
                table: "Register");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Location");
        }
    }
}
