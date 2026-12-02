using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaStoreLocationMedia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GoogleMapsUrl",
                table: "Location",
                type: "nvarchar(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StoreImageFile",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contents = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreImageFile", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StoreLocationImage",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Width = table.Column<int>(type: "int", nullable: false),
                    Height = table.Column<int>(type: "int", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreLocationImage", x => x.Id);
                    table.CheckConstraint("CK_StoreLocationImage_Limits", "[DisplayOrder] BETWEEN 0 AND 7 AND [SizeBytes] BETWEEN 1 AND 5242880 AND [Width] BETWEEN 1 AND 8192 AND [Height] BETWEEN 1 AND 8192 AND CAST([Width] AS bigint) * [Height] <= 16000000 AND [ContentType] IN ('image/jpeg','image/png')");
                    table.ForeignKey(
                        name: "FK_StoreLocationImage_Location_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoreLocationImage_StoreImageFile_Id",
                        column: x => x.Id,
                        principalTable: "StoreImageFile",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoreLocationImage_StoreId_DisplayOrder",
                table: "StoreLocationImage",
                columns: new[] { "StoreId", "DisplayOrder" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [StoreLocationImage]) OR EXISTS (SELECT 1 FROM [StoreImageFile])
                    OR EXISTS (SELECT 1 FROM [Location] WHERE [GoogleMapsUrl] IS NOT NULL)
                    THROW 51000, 'Cannot roll back store media while images or Maps links exist. Use a forward repair.', 1;
                """);
            migrationBuilder.DropTable(
                name: "StoreLocationImage");

            migrationBuilder.DropTable(
                name: "StoreImageFile");

            migrationBuilder.DropColumn(
                name: "GoogleMapsUrl",
                table: "Location");
        }
    }
}
