using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBarTileCache : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CachedBars",
                columns: table => new
                {
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    TileKey = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Address = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Latitude = table.Column<double>(type: "REAL", nullable: false),
                    Longitude = table.Column<double>(type: "REAL", nullable: false),
                    BeerFocused = table.Column<bool>(type: "INTEGER", nullable: false),
                    OpeningHours = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Website = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CachedBars", x => x.ExternalId);
                });

            migrationBuilder.CreateTable(
                name: "CachedBarTiles",
                columns: table => new
                {
                    TileKey = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    FetchedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    BarCount = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CachedBarTiles", x => x.TileKey);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CachedBars_Latitude_Longitude",
                table: "CachedBars",
                columns: new[] { "Latitude", "Longitude" });

            migrationBuilder.CreateIndex(
                name: "IX_CachedBars_TileKey",
                table: "CachedBars",
                column: "TileKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CachedBars");

            migrationBuilder.DropTable(
                name: "CachedBarTiles");
        }
    }
}
