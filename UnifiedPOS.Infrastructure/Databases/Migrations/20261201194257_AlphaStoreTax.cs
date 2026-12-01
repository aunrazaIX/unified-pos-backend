using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaStoreTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "TaxConfigurationRevision",
                table: "Location",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<bool>(
                name: "TaxEnabled",
                table: "Location",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TaxMode",
                table: "Location",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TaxRateBasisPoints",
                table: "Location",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "AppliedTaxConfigurationRevision",
                table: "CheckoutDraft",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SubtotalCents",
                table: "CheckoutDraft",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TaxAmountCents",
                table: "CheckoutDraft",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<bool>(
                name: "TaxEnabled",
                table: "CheckoutDraft",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TaxMode",
                table: "CheckoutDraft",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TaxRateBasisPoints",
                table: "CheckoutDraft",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Existing open drafts and completed local sales were zero-tax estimates.
            migrationBuilder.Sql("EXEC(N'UPDATE [CheckoutDraft] SET [SubtotalCents] = [TotalCents];');");

            migrationBuilder.CreateTable(
                name: "CheckoutQuote",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DraftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CashierId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegisterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Fingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ExpiresOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutQuote", x => x.Id);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Location_AlphaTax",
                table: "Location",
                sql: "[TaxRateBasisPoints] BETWEEN 0 AND 10000 AND [TaxMode] IN (0,1) AND [TaxConfigurationRevision] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutDraft_Tax",
                table: "CheckoutDraft",
                sql: "[SubtotalCents] BETWEEN 0 AND 10000000000 AND [TaxAmountCents] BETWEEN 0 AND 10000000000 AND [SubtotalCents] + [TaxAmountCents] = [TotalCents] AND [TaxRateBasisPoints] BETWEEN 0 AND 10000 AND [TaxMode] IN (0,1) AND [AppliedTaxConfigurationRevision] >= 0 AND ([TaxEnabled] = 1 OR ([TaxAmountCents] = 0 AND [TaxRateBasisPoints] = 0))");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutQuote_ExpiresOn",
                table: "CheckoutQuote",
                column: "ExpiresOn");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [Location] WHERE [TaxEnabled] = 1 OR [TaxRateBasisPoints] <> 0 OR [TaxMode] <> 0 OR [TaxConfigurationRevision] <> 0) OR EXISTS (SELECT 1 FROM [CheckoutDraft] WHERE [TaxEnabled] = 1 OR [TaxAmountCents] <> 0 OR [AppliedTaxConfigurationRevision] <> 0) OR EXISTS (SELECT 1 FROM [CheckoutQuote]) THROW 51000, 'Tax configuration or checkout quotes exist. Use a forward migration to preserve financial history.', 1;");
            migrationBuilder.DropTable(
                name: "CheckoutQuote");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Location_AlphaTax",
                table: "Location");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutDraft_Tax",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "TaxConfigurationRevision",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "TaxEnabled",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "TaxMode",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "TaxRateBasisPoints",
                table: "Location");

            migrationBuilder.DropColumn(
                name: "AppliedTaxConfigurationRevision",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "SubtotalCents",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "TaxAmountCents",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "TaxEnabled",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "TaxMode",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "TaxRateBasisPoints",
                table: "CheckoutDraft");
        }
    }
}
