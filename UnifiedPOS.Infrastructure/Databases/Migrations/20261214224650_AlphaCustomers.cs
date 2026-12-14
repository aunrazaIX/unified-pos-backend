using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaCustomers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Customer",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedOn",
                table: "Customer",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "Customer",
                type: "nvarchar(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "Customer",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "Revision",
                table: "Customer",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerId",
                table: "CheckoutDraft",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerName",
                table: "CheckoutDraft",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customer_Revision",
                table: "Customer",
                sql: "[Revision] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_CustomerId",
                table: "CheckoutDraft",
                column: "CustomerId");

            migrationBuilder.AddForeignKey(
                name: "FK_CheckoutDraft_Customer_CustomerId",
                table: "CheckoutDraft",
                column: "CustomerId",
                principalTable: "Customer",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CheckoutDraft_Customer_CustomerId",
                table: "CheckoutDraft");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customer_Revision",
                table: "Customer");

            migrationBuilder.DropIndex(
                name: "IX_CheckoutDraft_CustomerId",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "DeletedOn",
                table: "Customer");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "Customer");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "Customer");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "Customer");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "CustomerName",
                table: "CheckoutDraft");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Customer",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(160)",
                oldMaxLength: 160);
        }
    }
}
