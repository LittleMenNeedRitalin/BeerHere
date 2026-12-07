using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CacheServesStout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ServesStout",
                table: "CachedBars",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // the cached places were saved without this flag: mark every tile as old so it is downloaded again (the old places are shown meanwhile)
            migrationBuilder.Sql("UPDATE CachedBarTiles SET FetchedAt = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ServesStout",
                table: "CachedBars");
        }
    }
}
