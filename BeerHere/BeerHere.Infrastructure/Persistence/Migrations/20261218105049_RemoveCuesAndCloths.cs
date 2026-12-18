using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCuesAndCloths : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Pool cues and table cloths are no longer items. Nobody plays with one any more...
            migrationBuilder.Sql("UPDATE Users SET CueItemId = NULL, FeltItemId = NULL;");

            // ...and the ones people had are removed, except a few that are named in a game or a trade (they are only hidden, so that history still adds up).
            migrationBuilder.Sql(@"
DELETE FROM InventoryItems
WHERE KindKey IN ('ko', 'duk')
  AND NOT EXISTS (SELECT 1 FROM PoolGames g WHERE upper(g.ChallengerItemId) = upper(InventoryItems.Id) OR upper(g.InviteeItemId) = upper(InventoryItems.Id))
  AND NOT EXISTS (SELECT 1 FROM SprayDuels d WHERE upper(d.ChallengerItemId) = upper(InventoryItems.Id) OR upper(d.OpponentItemId) = upper(InventoryItems.Id))
  AND NOT EXISTS (SELECT 1 FROM ItemTrades t WHERE instr(upper(t.Offered), upper(InventoryItems.Id)) > 0 OR instr(upper(t.Requested), upper(InventoryItems.Id)) > 0);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
