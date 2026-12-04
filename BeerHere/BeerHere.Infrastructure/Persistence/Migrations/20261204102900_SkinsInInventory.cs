using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SkinsInInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PatternSeed",
                table: "InventoryItems",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SkinCategory",
                table: "InventoryItems",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SkinColor",
                table: "InventoryItems",
                type: "TEXT",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SkinGradeValue",
                table: "InventoryItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SkinId",
                table: "InventoryItems",
                type: "TEXT",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SkinImage",
                table: "InventoryItems",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SkinName",
                table: "InventoryItems",
                type: "TEXT",
                maxLength: 160,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PatternSeed",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "SkinCategory",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "SkinColor",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "SkinGradeValue",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "SkinId",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "SkinImage",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "SkinName",
                table: "InventoryItems");
        }
    }
}
