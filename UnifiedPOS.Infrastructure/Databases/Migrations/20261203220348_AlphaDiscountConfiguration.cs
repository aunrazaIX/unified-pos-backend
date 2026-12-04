using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AlphaDiscountConfiguration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Product_Id_OrganizationId",
                table: "Product",
                columns: new[] { "Id", "OrganizationId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Category_Id_OrganizationId",
                table: "Category",
                columns: new[] { "Id", "OrganizationId" });

            migrationBuilder.CreateTable(
                name: "DiscountConfiguration",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Coupon = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ConfigurationJson = table.Column<string>(type: "nvarchar(max)", maxLength: 65536, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountConfiguration", x => x.Id);
                    table.UniqueConstraint("AK_DiscountConfiguration_Id_OrganizationId", x => new { x.Id, x.OrganizationId });
                    table.CheckConstraint("CK_DiscountConfiguration_State", "[Revision] > 0 AND [State] IN ('draft','configured','paused','archived') AND ISJSON([ConfigurationJson]) = 1");
                    table.ForeignKey(
                        name: "FK_DiscountConfiguration_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiscountExclusionPolicy",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    ProductIdsJson = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountExclusionPolicy", x => x.Id);
                    table.UniqueConstraint("AK_DiscountExclusionPolicy_Id_OrganizationId", x => new { x.Id, x.OrganizationId });
                    table.CheckConstraint("CK_DiscountExclusionPolicy_Values", "[Revision] > 0 AND ISJSON([ProductIdsJson]) = 1");
                    table.ForeignKey(
                        name: "FK_DiscountExclusionPolicy_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiscountConfigurationVersion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiscountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ConfigurationJson = table.Column<string>(type: "nvarchar(max)", maxLength: 65536, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountConfigurationVersion", x => x.Id);
                    table.CheckConstraint("CK_DiscountConfigurationVersion_Values", "[Revision] > 0 AND [State] IN ('draft','configured','paused','archived') AND ISJSON([ConfigurationJson]) = 1");
                    table.ForeignKey(
                        name: "FK_DiscountConfigurationVersion_DiscountConfiguration_DiscountId_OrganizationId",
                        columns: x => new { x.DiscountId, x.OrganizationId },
                        principalTable: "DiscountConfiguration",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiscountExclusionPolicyVersion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    ProductIdsJson = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountExclusionPolicyVersion", x => x.Id);
                    table.CheckConstraint("CK_DiscountExclusionPolicyVersion_Values", "[Revision] > 0 AND ISJSON([ProductIdsJson]) = 1");
                    table.ForeignKey(
                        name: "FK_DiscountExclusionPolicyVersion_DiscountExclusionPolicy_PolicyId_OrganizationId",
                        columns: x => new { x.PolicyId, x.OrganizationId },
                        principalTable: "DiscountExclusionPolicy",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiscountReference",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiscountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PolicyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountReference", x => x.Id);
                    table.CheckConstraint("CK_DiscountReference_Shape", "(([DiscountId] IS NOT NULL AND [PolicyId] IS NULL AND [Kind] <> 'global-product') OR ([DiscountId] IS NULL AND [PolicyId] IS NOT NULL AND [Kind] = 'global-product')) AND (([ProductId] IS NOT NULL AND [CategoryId] IS NULL AND [StoreId] IS NULL AND [Kind] IN ('qualifying-product','qualifying-excluded-product','reward-product','reward-excluded-product','global-product')) OR ([CategoryId] IS NOT NULL AND [ProductId] IS NULL AND [StoreId] IS NULL AND [Kind] IN ('qualifying-category','qualifying-excluded-category','reward-category','reward-excluded-category')) OR ([StoreId] IS NOT NULL AND [ProductId] IS NULL AND [CategoryId] IS NULL AND [Kind] = 'store'))");
                    table.ForeignKey(
                        name: "FK_DiscountReference_Category_CategoryId_OrganizationId",
                        columns: x => new { x.CategoryId, x.OrganizationId },
                        principalTable: "Category",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountReference_DiscountConfiguration_DiscountId_OrganizationId",
                        columns: x => new { x.DiscountId, x.OrganizationId },
                        principalTable: "DiscountConfiguration",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountReference_DiscountExclusionPolicy_PolicyId_OrganizationId",
                        columns: x => new { x.PolicyId, x.OrganizationId },
                        principalTable: "DiscountExclusionPolicy",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountReference_Location_StoreId_OrganizationId",
                        columns: x => new { x.StoreId, x.OrganizationId },
                        principalTable: "Location",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountReference_Product_ProductId_OrganizationId",
                        columns: x => new { x.ProductId, x.OrganizationId },
                        principalTable: "Product",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Coupon",
                table: "DiscountConfiguration",
                columns: new[] { "OrganizationId", "Coupon" },
                unique: true,
                filter: "[Coupon] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Name_Id",
                table: "DiscountConfiguration",
                columns: new[] { "OrganizationId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfigurationVersion_DiscountId_OrganizationId",
                table: "DiscountConfigurationVersion",
                columns: new[] { "DiscountId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfigurationVersion_DiscountId_Revision",
                table: "DiscountConfigurationVersion",
                columns: new[] { "DiscountId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscountExclusionPolicy_OrganizationId",
                table: "DiscountExclusionPolicy",
                column: "OrganizationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscountExclusionPolicyVersion_PolicyId_OrganizationId",
                table: "DiscountExclusionPolicyVersion",
                columns: new[] { "PolicyId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountExclusionPolicyVersion_PolicyId_Revision",
                table: "DiscountExclusionPolicyVersion",
                columns: new[] { "PolicyId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_CategoryId_OrganizationId",
                table: "DiscountReference",
                columns: new[] { "CategoryId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_DiscountId_Kind_CategoryId",
                table: "DiscountReference",
                columns: new[] { "DiscountId", "Kind", "CategoryId" },
                unique: true,
                filter: "[DiscountId] IS NOT NULL AND [CategoryId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_DiscountId_Kind_ProductId",
                table: "DiscountReference",
                columns: new[] { "DiscountId", "Kind", "ProductId" },
                unique: true,
                filter: "[DiscountId] IS NOT NULL AND [ProductId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_DiscountId_Kind_StoreId",
                table: "DiscountReference",
                columns: new[] { "DiscountId", "Kind", "StoreId" },
                unique: true,
                filter: "[DiscountId] IS NOT NULL AND [StoreId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_DiscountId_OrganizationId",
                table: "DiscountReference",
                columns: new[] { "DiscountId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_PolicyId_OrganizationId",
                table: "DiscountReference",
                columns: new[] { "PolicyId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_PolicyId_ProductId",
                table: "DiscountReference",
                columns: new[] { "PolicyId", "ProductId" },
                unique: true,
                filter: "[PolicyId] IS NOT NULL AND [ProductId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_ProductId_OrganizationId",
                table: "DiscountReference",
                columns: new[] { "ProductId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_StoreId_OrganizationId",
                table: "DiscountReference",
                columns: new[] { "StoreId", "OrganizationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [DiscountConfiguration]) OR EXISTS (SELECT 1 FROM [DiscountExclusionPolicy]) OR EXISTS (SELECT 1 FROM [DiscountConfigurationVersion]) OR EXISTS (SELECT 1 FROM [DiscountExclusionPolicyVersion]) OR EXISTS (SELECT 1 FROM [DiscountReference]) THROW 51000, 'Discount configuration history exists. Use a forward repair instead of dropping it.', 1;");
            migrationBuilder.DropTable(
                name: "DiscountConfigurationVersion");

            migrationBuilder.DropTable(
                name: "DiscountExclusionPolicyVersion");

            migrationBuilder.DropTable(
                name: "DiscountReference");

            migrationBuilder.DropTable(
                name: "DiscountConfiguration");

            migrationBuilder.DropTable(
                name: "DiscountExclusionPolicy");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Product_Id_OrganizationId",
                table: "Product");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Category_Id_OrganizationId",
                table: "Category");
        }
    }
}
