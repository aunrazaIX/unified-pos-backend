using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaProductPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "Product",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PriceCents",
                table: "Product",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Revision",
                table: "Product",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<string>(
                name: "PriceOverrideReason",
                table: "CheckoutDraftLine",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PriceSource",
                table: "CheckoutDraftLine",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "catalog");

            migrationBuilder.AddColumn<long>(
                name: "ServerPriceCents",
                table: "CheckoutDraftLine",
                type: "bigint",
                nullable: true);

            // Legacy decimal prices become authoritative minor units (all supported currencies have two minor digits).
            // A zero legacy price cannot be told apart from "never priced", so it stays unpriced.
            // EXEC defers compilation so the idempotent script can reference columns added earlier in the same batch.
            migrationBuilder.Sql("""
                EXEC(N'UPDATE p SET p.PriceCents = CAST(ROUND(p.Price * 100, 0) AS bigint), p.Currency = o.Currency
                FROM [Product] p INNER JOIN [Organization] o ON o.Id = p.OrganizationId
                WHERE p.Price > 0 AND p.Price * 100 <= 10000000000;');
                """);

            // Existing draft and completed-sale lines were hand-entered prices; record them honestly as overrides.
            migrationBuilder.Sql("EXEC(N'UPDATE [CheckoutDraftLine] SET [PriceSource] = ''override'';');");

            migrationBuilder.CreateTable(
                name: "StoreProductPrice",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PriceCents = table.Column<long>(type: "bigint", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreProductPrice", x => x.Id);
                    table.CheckConstraint("CK_StoreProductPrice_Values", "([PriceCents] IS NULL OR [PriceCents] BETWEEN 0 AND 10000000000) AND [Revision] > 0");
                    table.ForeignKey(
                        name: "FK_StoreProductPrice_Location_StoreId_OrganizationId",
                        columns: x => new { x.StoreId, x.OrganizationId },
                        principalTable: "Location",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoreProductPrice_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Product_AlphaPrice",
                table: "Product",
                sql: "([PriceCents] IS NULL OR ([PriceCents] BETWEEN 0 AND 10000000000 AND [Currency] IS NOT NULL)) AND [Revision] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutDraftLine_PriceSource",
                table: "CheckoutDraftLine",
                sql: "[PriceSource] IN ('catalog','override') AND ([ServerPriceCents] IS NULL OR [ServerPriceCents] BETWEEN 0 AND 10000000000) AND ([PriceSource] = 'override' OR ([ServerPriceCents] IS NOT NULL AND [ServerPriceCents] = [UnitPriceCents]))");

            migrationBuilder.CreateIndex(
                name: "IX_StoreProductPrice_ProductId",
                table: "StoreProductPrice",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreProductPrice_StoreId_OrganizationId",
                table: "StoreProductPrice",
                columns: new[] { "StoreId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreProductPrice_StoreId_ProductId",
                table: "StoreProductPrice",
                columns: new[] { "StoreId", "ProductId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StoreProductPrice");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Product_AlphaPrice",
                table: "Product");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutDraftLine_PriceSource",
                table: "CheckoutDraftLine");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Product");

            migrationBuilder.DropColumn(
                name: "PriceCents",
                table: "Product");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "Product");

            migrationBuilder.DropColumn(
                name: "PriceOverrideReason",
                table: "CheckoutDraftLine");

            migrationBuilder.DropColumn(
                name: "PriceSource",
                table: "CheckoutDraftLine");

            migrationBuilder.DropColumn(
                name: "ServerPriceCents",
                table: "CheckoutDraftLine");
        }
    }
}
