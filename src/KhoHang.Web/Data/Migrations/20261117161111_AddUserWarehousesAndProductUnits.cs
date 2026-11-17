using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KhoHang.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUserWarehousesAndProductUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ConversionRate",
                table: "StockTransferLines",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<int>(
                name: "UnitId",
                table: "StockTransferLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ConversionRate",
                table: "GoodsReceiptLines",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<int>(
                name: "UnitId",
                table: "GoodsReceiptLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ConversionRate",
                table: "GoodsIssueLines",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<int>(
                name: "UnitId",
                table: "GoodsIssueLines",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProductUnits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    UnitId = table.Column<int>(type: "int", nullable: false),
                    ConversionRate = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    Barcode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductUnits_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductUnits_Units_UnitId",
                        column: x => x.UnitId,
                        principalTable: "Units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserWarehouses",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserWarehouses", x => new { x.UserId, x.WarehouseId });
                    table.ForeignKey(
                        name: "FK_UserWarehouses_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserWarehouses_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferLines_UnitId",
                table: "StockTransferLines",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptLines_UnitId",
                table: "GoodsReceiptLines",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsIssueLines_UnitId",
                table: "GoodsIssueLines",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductUnits_Barcode",
                table: "ProductUnits",
                column: "Barcode",
                unique: true,
                filter: "[Barcode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProductUnits_ProductId_UnitId",
                table: "ProductUnits",
                columns: new[] { "ProductId", "UnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductUnits_UnitId",
                table: "ProductUnits",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_UserWarehouses_WarehouseId",
                table: "UserWarehouses",
                column: "WarehouseId");

            migrationBuilder.AddForeignKey(
                name: "FK_GoodsIssueLines_Units_UnitId",
                table: "GoodsIssueLines",
                column: "UnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_GoodsReceiptLines_Units_UnitId",
                table: "GoodsReceiptLines",
                column: "UnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StockTransferLines_Units_UnitId",
                table: "StockTransferLines",
                column: "UnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GoodsIssueLines_Units_UnitId",
                table: "GoodsIssueLines");

            migrationBuilder.DropForeignKey(
                name: "FK_GoodsReceiptLines_Units_UnitId",
                table: "GoodsReceiptLines");

            migrationBuilder.DropForeignKey(
                name: "FK_StockTransferLines_Units_UnitId",
                table: "StockTransferLines");

            migrationBuilder.DropTable(
                name: "ProductUnits");

            migrationBuilder.DropTable(
                name: "UserWarehouses");

            migrationBuilder.DropIndex(
                name: "IX_StockTransferLines_UnitId",
                table: "StockTransferLines");

            migrationBuilder.DropIndex(
                name: "IX_GoodsReceiptLines_UnitId",
                table: "GoodsReceiptLines");

            migrationBuilder.DropIndex(
                name: "IX_GoodsIssueLines_UnitId",
                table: "GoodsIssueLines");

            migrationBuilder.DropColumn(
                name: "ConversionRate",
                table: "StockTransferLines");

            migrationBuilder.DropColumn(
                name: "UnitId",
                table: "StockTransferLines");

            migrationBuilder.DropColumn(
                name: "ConversionRate",
                table: "GoodsReceiptLines");

            migrationBuilder.DropColumn(
                name: "UnitId",
                table: "GoodsReceiptLines");

            migrationBuilder.DropColumn(
                name: "ConversionRate",
                table: "GoodsIssueLines");

            migrationBuilder.DropColumn(
                name: "UnitId",
                table: "GoodsIssueLines");
        }
    }
}
