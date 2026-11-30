using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class FrontendAlpha : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [Product] p LEFT JOIN [Location] l ON l.[Id] = p.[SubmittedAtLocationId] AND l.[OrganizationId] = p.[OrganizationId] WHERE p.[SubmittedAtLocationId] IS NOT NULL AND l.[Id] IS NULL) THROW 51000, 'Review invalid product origin references before applying FrontendAlpha. No records were changed.', 1;");
            migrationBuilder.AddColumn<Guid>(
                name: "SelectedStoreId",
                table: "Session",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Product",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "NormalizedName",
                table: "Product",
                type: "nvarchar(800)",
                maxLength: 800,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SyncedOn",
                table: "Product",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_User_Id_OrganizationId",
                table: "User",
                columns: new[] { "Id", "OrganizationId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Register_Id_LocationId",
                table: "Register",
                columns: new[] { "Id", "LocationId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Location_Id_OrganizationId",
                table: "Location",
                columns: new[] { "Id", "OrganizationId" });

            migrationBuilder.CreateTable(
                name: "CheckoutDraft",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegisterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CashierId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    CashierName = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    RegisterName = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    TotalCents = table.Column<long>(type: "bigint", nullable: false),
                    PlannedCashCents = table.Column<long>(type: "bigint", nullable: false),
                    PlannedCardCents = table.Column<long>(type: "bigint", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    DeletedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutDraft", x => x.Id);
                    table.CheckConstraint("CK_CheckoutDraft_Amounts", "[TotalCents] >= 0 AND [TotalCents] <= 10000000000 AND [PlannedCashCents] >= 0 AND [PlannedCardCents] >= 0 AND [PlannedCashCents] + [PlannedCardCents] = [TotalCents] AND [Revision] > 0");
                    table.ForeignKey(
                        name: "FK_CheckoutDraft_Location_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CheckoutDraft_Location_StoreId_OrganizationId",
                        columns: x => new { x.StoreId, x.OrganizationId },
                        principalTable: "Location",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CheckoutDraft_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CheckoutDraft_Register_RegisterId",
                        column: x => x.RegisterId,
                        principalTable: "Register",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CheckoutDraft_Register_RegisterId_StoreId",
                        columns: x => new { x.RegisterId, x.StoreId },
                        principalTable: "Register",
                        principalColumns: new[] { "Id", "LocationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CheckoutDraft_User_CashierId",
                        column: x => x.CashierId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CheckoutDraft_User_CashierId_OrganizationId",
                        columns: x => new { x.CashierId, x.OrganizationId },
                        principalTable: "User",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CheckoutDraftLine",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CheckoutDraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Sku = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitPriceCents = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutDraftLine", x => x.Id);
                    table.CheckConstraint("CK_CheckoutDraftLine_Values", "[Quantity] BETWEEN 1 AND 999 AND [UnitPriceCents] BETWEEN 0 AND 10000000000");
                    table.ForeignKey(
                        name: "FK_CheckoutDraftLine_CheckoutDraft_CheckoutDraftId",
                        column: x => x.CheckoutDraftId,
                        principalTable: "CheckoutDraft",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CheckoutDraftLine_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Session_SelectedStoreId",
                table: "Session",
                column: "SelectedStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_OrganizationId_NormalizedName",
                table: "Product",
                columns: new[] { "OrganizationId", "NormalizedName" },
                unique: true,
                filter: "[NormalizedName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Product_SubmittedAtLocationId",
                table: "Product",
                column: "SubmittedAtLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_CashierId_OrganizationId",
                table: "CheckoutDraft",
                columns: new[] { "CashierId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_OrganizationId_StoreId_CashierId_CompletedOn",
                table: "CheckoutDraft",
                columns: new[] { "OrganizationId", "StoreId", "CashierId", "CompletedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_RegisterId_StoreId",
                table: "CheckoutDraft",
                columns: new[] { "RegisterId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_StoreId_OrganizationId",
                table: "CheckoutDraft",
                columns: new[] { "StoreId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraftLine_CheckoutDraftId_ProductId",
                table: "CheckoutDraftLine",
                columns: new[] { "CheckoutDraftId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraftLine_ProductId",
                table: "CheckoutDraftLine",
                column: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_Product_Location_SubmittedAtLocationId",
                table: "Product",
                column: "SubmittedAtLocationId",
                principalTable: "Location",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Session_Location_SelectedStoreId",
                table: "Session",
                column: "SelectedStoreId",
                principalTable: "Location",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [CheckoutDraft]) OR EXISTS (SELECT 1 FROM [Product] WHERE [NormalizedName] IS NOT NULL OR [SyncedOn] IS NOT NULL OR [Description] <> N'') OR EXISTS (SELECT 1 FROM [Session] WHERE [SelectedStoreId] IS NOT NULL) THROW 51000, 'FrontendAlpha contains data. Use a forward migration; rollback would lose records or metadata.', 1;");
            migrationBuilder.DropForeignKey(
                name: "FK_Product_Location_SubmittedAtLocationId",
                table: "Product");

            migrationBuilder.DropForeignKey(
                name: "FK_Session_Location_SelectedStoreId",
                table: "Session");

            migrationBuilder.DropTable(
                name: "CheckoutDraftLine");

            migrationBuilder.DropTable(
                name: "CheckoutDraft");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_User_Id_OrganizationId",
                table: "User");

            migrationBuilder.DropIndex(
                name: "IX_Session_SelectedStoreId",
                table: "Session");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Register_Id_LocationId",
                table: "Register");

            migrationBuilder.DropIndex(
                name: "IX_Product_OrganizationId_NormalizedName",
                table: "Product");

            migrationBuilder.DropIndex(
                name: "IX_Product_SubmittedAtLocationId",
                table: "Product");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Location_Id_OrganizationId",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "SelectedStoreId",
                table: "Session");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Product");

            migrationBuilder.DropColumn(
                name: "NormalizedName",
                table: "Product");

            migrationBuilder.DropColumn(
                name: "SyncedOn",
                table: "Product");
        }
    }
}
