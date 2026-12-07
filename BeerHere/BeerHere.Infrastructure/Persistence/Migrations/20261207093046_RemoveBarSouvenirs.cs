using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveBarSouvenirs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // the bars no longer have souvenirs (corks, chalk, darts and so on): the ones people already found are removed, unless they are put up in a game right now
            migrationBuilder.Sql("DELETE FROM InventoryItems WHERE SkinId IS NULL AND KindKey NOT IN ('ko', 'duk') AND LockedInGameId IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
