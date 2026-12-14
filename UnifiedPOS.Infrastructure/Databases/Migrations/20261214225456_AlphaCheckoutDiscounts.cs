using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaCheckoutDiscounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountConfigurationVersion_Values",
                table: "DiscountConfigurationVersion");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountConfiguration_State",
                table: "DiscountConfiguration");

            migrationBuilder.AddColumn<int>(
                name: "CashierManualDiscountLimitBasisPoints",
                table: "Organization",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "DiscountSettingsRevision",
                table: "Organization",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "DiscountCents",
                table: "CheckoutDraft",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "DiscountApproval",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegisterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MaxBasisPoints = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ExpiresOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountApproval", x => x.Id);
                    table.CheckConstraint("CK_DiscountApproval_Values", "[MaxBasisPoints] BETWEEN 1 AND 10000");
                    table.ForeignKey(
                        name: "FK_DiscountApproval_Location_StoreId_OrganizationId",
                        columns: x => new { x.StoreId, x.OrganizationId },
                        principalTable: "Location",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountApproval_Register_RegisterId_StoreId",
                        columns: x => new { x.RegisterId, x.StoreId },
                        principalTable: "Register",
                        principalColumns: new[] { "Id", "LocationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountApproval_User_ApprovedBy",
                        column: x => x.ApprovedBy,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CheckoutDraftDiscount",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CheckoutDraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiscountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DiscountRevision = table.Column<long>(type: "bigint", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ApprovalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutDraftDiscount", x => x.Id);
                    table.CheckConstraint("CK_CheckoutDraftDiscount_Values", "[AmountCents] > 0 AND [Source] IN ('automatic','coupon','manual','cashier')");
                    table.ForeignKey(
                        name: "FK_CheckoutDraftDiscount_CheckoutDraft_CheckoutDraftId",
                        column: x => x.CheckoutDraftId,
                        principalTable: "CheckoutDraft",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CheckoutDraftDiscount_DiscountApproval_ApprovalId",
                        column: x => x.ApprovalId,
                        principalTable: "DiscountApproval",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CheckoutDraftDiscount_DiscountConfiguration_DiscountId",
                        column: x => x.DiscountId,
                        principalTable: "DiscountConfiguration",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Organization_ManualDiscountLimit",
                table: "Organization",
                sql: "[CashierManualDiscountLimitBasisPoints] BETWEEN 0 AND 10000 AND [DiscountSettingsRevision] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountConfigurationVersion_Values",
                table: "DiscountConfigurationVersion",
                sql: "[Revision] > 0 AND [State] IN ('draft','configured','active','paused','archived') AND ISJSON([ConfigurationJson]) = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountConfiguration_State",
                table: "DiscountConfiguration",
                sql: "[Revision] > 0 AND [State] IN ('draft','configured','active','paused','archived') AND ISJSON([ConfigurationJson]) = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutDraft_Discount",
                table: "CheckoutDraft",
                sql: "[DiscountCents] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraftDiscount_ApprovalId",
                table: "CheckoutDraftDiscount",
                column: "ApprovalId");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraftDiscount_CheckoutDraftId",
                table: "CheckoutDraftDiscount",
                column: "CheckoutDraftId");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraftDiscount_DiscountId",
                table: "CheckoutDraftDiscount",
                column: "DiscountId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountApproval_ApprovedBy",
                table: "DiscountApproval",
                column: "ApprovedBy");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountApproval_DraftId_ExpiresOn",
                table: "DiscountApproval",
                columns: new[] { "DraftId", "ExpiresOn" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountApproval_RegisterId_StoreId",
                table: "DiscountApproval",
                columns: new[] { "RegisterId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountApproval_StoreId_OrganizationId",
                table: "DiscountApproval",
                columns: new[] { "StoreId", "OrganizationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CheckoutDraftDiscount");

            migrationBuilder.DropTable(
                name: "DiscountApproval");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Organization_ManualDiscountLimit",
                table: "Organization");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountConfigurationVersion_Values",
                table: "DiscountConfigurationVersion");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountConfiguration_State",
                table: "DiscountConfiguration");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutDraft_Discount",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "CashierManualDiscountLimitBasisPoints",
                table: "Organization");

            migrationBuilder.DropColumn(
                name: "DiscountSettingsRevision",
                table: "Organization");

            migrationBuilder.DropColumn(
                name: "DiscountCents",
                table: "CheckoutDraft");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountConfigurationVersion_Values",
                table: "DiscountConfigurationVersion",
                sql: "[Revision] > 0 AND [State] IN ('draft','configured','paused','archived') AND ISJSON([ConfigurationJson]) = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountConfiguration_State",
                table: "DiscountConfiguration",
                sql: "[Revision] > 0 AND [State] IN ('draft','configured','paused','archived') AND ISJSON([ConfigurationJson]) = 1");
        }
    }
}
