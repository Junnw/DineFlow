using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DineFlow.Migrations
{
    /// <inheritdoc />
    public partial class OwnerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Products",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CategoryCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NameMs = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NameZhHans = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DescriptionEn = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DescriptionMs = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DescriptionZhHans = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Portion = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    UnitsPerPack = table.Column<int>(type: "int", nullable: false),
                    PriceMyr = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Revision = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Products", x => x.Id);
                    table.CheckConstraint("CK_Product_Price", "[PriceMyr] > 0");
                    table.CheckConstraint("CK_Product_Units", "[UnitsPerPack] >= 1");
                });

            migrationBuilder.CreateTable(
                name: "BranchHiddenProducts",
                columns: table => new
                {
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BranchHiddenProducts", x => new { x.BranchId, x.ProductId });
                    table.ForeignKey(
                        name: "FK_BranchHiddenProducts_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BranchHiddenProducts_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_ProductId",
                table: "OrderLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_BranchHiddenProducts_ProductId",
                table: "BranchHiddenProducts",
                column: "ProductId");

            // Freeze the legacy values here so later catalog edits cannot change this migration.
            migrationBuilder.Sql("""
                INSERT Products (Id, CategoryCode, NameEn, NameMs, NameZhHans, DescriptionEn, DescriptionMs, DescriptionZhHans, Portion, UnitsPerPack, PriceMyr)
                SELECT Id, Category, Name, Name, Name, Portion, Portion, Portion, Portion, Units, Price
                FROM (VALUES
                    (N'SG01', N'signature', N'Egg tart', N'1 box of 6 egg tarts', 6, 29.28),
                    (N'SG02', N'signature', N'Egg tarts, two', N'1 pack of 2 egg tarts', 2, 9.81),
                    (N'SG03', N'signature', N'Polo bun', N'1 bun', 1, 8.15),
                    (N'SG04', N'signature', N'Honey polo', N'1 bun', 1, 9.06),
                    (N'R01', N'nasi-lemak', N'Signature nasi lemak', N'1 individual main serving', 1, 19.17),
                    (N'R02', N'nasi-lemak', N'Fried chicken nasi lemak', N'1 individual main serving', 1, 16.9),
                    (N'R03', N'nasi-lemak', N'Curry chicken nasi lemak', N'1 individual main serving', 1, 16.9),
                    (N'R04', N'nasi-lemak', N'Rendang chicken nasi lemak', N'1 individual main serving', 1, 19.93),
                    (N'R05', N'nasi-lemak', N'Chicken rendang biryani', N'1 individual main serving', 1, 20.68),
                    (N'MS01', N'mee-siam', N'Signature mee siam', N'1 individual main serving', 1, 19.93),
                    (N'MS02', N'mee-siam', N'Fried chicken mee siam', N'1 individual main serving', 1, 17.66),
                    (N'MS03', N'mee-siam', N'Curry chicken mee siam', N'1 individual main serving', 1, 16.9),
                    (N'MS04', N'mee-siam', N'Chicken rendang mee siam', N'1 individual main serving', 1, 20.68),
                    (N'MS05', N'mee-siam', N'Beef rendang mee siam', N'1 individual main serving', 1, 22.94),
                    (N'T01', N'toast', N'Coconut kaya toast', N'1 sandwich (2 slices)', 1, 4.46),
                    (N'T02', N'toast', N'Pandan kaya toast', N'1 sandwich (2 slices)', 1, 4.46),
                    (N'T03', N'toast', N'Sugar toast', N'1 sandwich (2 slices)', 1, 3.93),
                    (N'T04', N'toast', N'Peanut toast', N'1 sandwich (2 slices)', 1, 9.74),
                    (N'T05', N'toast', N'Egg mayo toast', N'1 sandwich (2 slices)', 1, 8.98),
                    (N'C01', N'curry', N'Curry chicken rice', N'1 individual main serving', 1, 16.9),
                    (N'C02', N'curry', N'Curry laksa', N'1 individual main serving', 1, 16.15),
                    (N'C03', N'curry', N'Dry curry mee pok', N'1 individual main serving', 1, 16.9),
                    (N'C04', N'curry', N'Curry chicken toast', N'1 serving of toast with chicken curry', 1, 13.89),
                    (N'N01', N'noodles', N'Char kuey teow', N'1 individual main serving', 1, 18.42),
                    (N'N02', N'noodles', N'Chicken hor fun', N'1 individual main serving', 1, 16.9),
                    (N'N03', N'noodles', N'Prawn noodles', N'1 individual main serving', 1, 22.19),
                    (N'N04', N'noodles', N'Mamak noodles', N'1 individual main serving', 1, 16.9),
                    (N'N05', N'noodles', N'Mee rebus', N'1 individual main serving', 1, 16.15),
                    (N'KH01', N'kampung-mee-hoon', N'Signature mee hoon', N'1 individual main serving', 1, 18.42),
                    (N'KH02', N'kampung-mee-hoon', N'Fried chicken mee hoon', N'1 individual main serving', 1, 16.15),
                    (N'KH03', N'kampung-mee-hoon', N'Curry chicken mee hoon', N'1 individual main serving', 1, 16.9),
                    (N'KH04', N'kampung-mee-hoon', N'Chicken rendang mee hoon', N'1 individual main serving', 1, 19.17),
                    (N'KH05', N'kampung-mee-hoon', N'Beef rendang mee hoon', N'1 individual main serving', 1, 21.43),
                    (N'V01', N'vegetarian', N'Vegetarian mince rice', N'1 individual main serving', 1, 17.66),
                    (N'V02', N'vegetarian', N'Vegetarian laksa', N'1 individual main serving', 1, 21.43),
                    (N'V03', N'vegetarian', N'Vegetarian sambal fish rice', N'1 individual main serving', 1, 21.43),
                    (N'V04', N'vegetarian', N'Vegetarian curry fish rice', N'1 individual main serving', 1, 21.43),
                    (N'V05', N'vegetarian', N'Vegetarian rendang chicken rice', N'1 individual main serving', 1, 21.43),
                    (N'S01', N'snacks', N'Soft-boiled eggs', N'1 serving of 2 eggs', 2, 4),
                    (N'S02', N'snacks', N'Fried chicken', N'1 side serving', 1, 13.89),
                    (N'S03', N'snacks', N'Curry fish balls', N'1 serving of 5 fish balls', 5, 8.22),
                    (N'S04', N'snacks', N'Fruit rojak', N'1 side serving', 1, 15.4),
                    (N'S05', N'snacks', N'Chicken rendang', N'1 side serving', 1, 14.64),
                    (N'M01', N'mango', N'Mango ice', N'1 dessert cup', 1, 20.3),
                    (N'M02', N'mango', N'Mango pomelo', N'1 dessert cup', 1, 15.02),
                    (N'M03', N'mango', N'Mango pomelo ice cream', N'1 dessert cup', 1, 17.28),
                    (N'M04', N'mango', N'Mango sago', N'1 dessert cup', 1, 12.75),
                    (N'M05', N'mango', N'Mango sago grass jelly', N'1 dessert cup', 1, 15.02),
                    (N'DS01', N'desserts', N'Snow swallow peach gum', N'1 bowl', 1, 12.75),
                    (N'DS02', N'desserts', N'Peach gum snow fungus', N'1 bowl', 1, 12),
                    (N'DS03', N'desserts', N'Longan sea coconut', N'1 bowl', 1, 11.25),
                    (N'DS04', N'desserts', N'Black rice tang yuan', N'1 bowl', 1, 9.74),
                    (N'DS05', N'desserts', N'Red bean tang yuan', N'1 bowl', 1, 9.74),
                    (N'D01', N'beverages', N'Kopi', N'1 regular cup (250 mL)', 1, 5.66),
                    (N'D02', N'beverages', N'Kopi O', N'1 regular cup (250 mL)', 1, 5.66),
                    (N'D03', N'beverages', N'Kopi C', N'1 regular cup (250 mL)', 1, 5.89),
                    (N'D04', N'beverages', N'Milk tea', N'1 regular cup (250 mL)', 1, 5.66),
                    (N'D05', N'beverages', N'Hainanese cham', N'1 regular cup (250 mL)', 1, 5.58)
                ) legacy(Id, Category, Name, Portion, Units, Price);
                DECLARE @missing nvarchar(max);
                SELECT @missing = STRING_AGG(CONVERT(nvarchar(max), x.ProductId), ', ')
                FROM (SELECT DISTINCT l.ProductId FROM OrderLines l
                      WHERE NOT EXISTS (SELECT 1 FROM Products p WHERE p.Id=l.ProductId COLLATE Latin1_General_100_BIN2)) x;
                IF @missing IS NOT NULL
                BEGIN
                    DECLARE @message nvarchar(2048) = CONCAT('Unmapped historical ProductId(s): ', @missing);
                    THROW 51001, @message, 1;
                END
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderLines_Products_ProductId",
                table: "OrderLines",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrderLines_Products_ProductId",
                table: "OrderLines");

            migrationBuilder.DropTable(
                name: "BranchHiddenProducts");

            migrationBuilder.DropTable(
                name: "Products");

            migrationBuilder.DropIndex(
                name: "IX_OrderLines_ProductId",
                table: "OrderLines");
        }
    }
}
