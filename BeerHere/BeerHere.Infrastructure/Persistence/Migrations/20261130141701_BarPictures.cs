using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BarPictures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The map data cached so far has no pictures. Make every cached tile count as old, so it is downloaded
            // again (with pictures) the next time it is looked at.
            migrationBuilder.Sql("UPDATE CachedBarTiles SET FetchedAt = 0;");

            migrationBuilder.AddColumn<string>(
                name: "ImageSourceUrl",
                table: "CachedBars",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "CachedBars",
                type: "TEXT",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImageSourceUrl",
                table: "CachedBars");

            migrationBuilder.DropColumn(
                name: "ImageUrl",
                table: "CachedBars");
        }
    }
}
