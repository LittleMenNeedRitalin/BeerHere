using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MenuBeerPrice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BeerPrice",
                table: "MenuScans",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PriceEvidence",
                table: "MenuScans",
                type: "TEXT",
                nullable: true);

            // look at the websites again, so the prices are read from the menus that were already scanned
            migrationBuilder.Sql("UPDATE MenuScans SET CheckedAt = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BeerPrice",
                table: "MenuScans");

            migrationBuilder.DropColumn(
                name: "PriceEvidence",
                table: "MenuScans");
        }
    }
}
