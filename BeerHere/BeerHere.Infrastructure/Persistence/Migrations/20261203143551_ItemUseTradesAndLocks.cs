using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemUseTradesAndLocks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CueItemId",
                table: "Users",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FeltItemId",
                table: "Users",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ChallengerItemId",
                table: "PoolGames",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InviteeItemId",
                table: "PoolGames",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ItemsSettled",
                table: "PoolGames",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "LockedInGameId",
                table: "InventoryItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ItemTrades",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FromId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ToId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Offered = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                    Requested = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemTrades", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ItemTrades_FromId",
                table: "ItemTrades",
                column: "FromId");

            migrationBuilder.CreateIndex(
                name: "IX_ItemTrades_ToId",
                table: "ItemTrades",
                column: "ToId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ItemTrades");

            migrationBuilder.DropColumn(
                name: "CueItemId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "FeltItemId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ChallengerItemId",
                table: "PoolGames");

            migrationBuilder.DropColumn(
                name: "InviteeItemId",
                table: "PoolGames");

            migrationBuilder.DropColumn(
                name: "ItemsSettled",
                table: "PoolGames");

            migrationBuilder.DropColumn(
                name: "LockedInGameId",
                table: "InventoryItems");
        }
    }
}
