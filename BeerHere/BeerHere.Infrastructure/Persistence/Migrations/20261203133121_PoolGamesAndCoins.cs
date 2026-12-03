using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PoolGamesAndCoins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Coins",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: 100);

            migrationBuilder.CreateTable(
                name: "PoolGames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayerOneId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayerTwoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ChallengerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    TurnId = table.Column<Guid>(type: "TEXT", nullable: true),
                    WinnerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    End = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    Variant = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Stake = table.Column<int>(type: "INTEGER", nullable: false),
                    StakesTaken = table.Column<bool>(type: "INTEGER", nullable: false),
                    Settled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ShotSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    TurnStartedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    MissedTurnsInARow = table.Column<int>(type: "INTEGER", nullable: false),
                    Balls = table.Column<string>(type: "TEXT", maxLength: 600, nullable: false),
                    PlayerOneGroup = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    TableBroken = table.Column<bool>(type: "INTEGER", nullable: false),
                    BallInHand = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ShotCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastShotBy = table.Column<Guid>(type: "TEXT", nullable: true),
                    LastShot = table.Column<string>(type: "TEXT", nullable: false),
                    LastShotPotted = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    LastShotFoul = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PoolGames", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PoolGames_PlayerOneId",
                table: "PoolGames",
                column: "PlayerOneId");

            migrationBuilder.CreateIndex(
                name: "IX_PoolGames_PlayerTwoId",
                table: "PoolGames",
                column: "PlayerTwoId");

            migrationBuilder.CreateIndex(
                name: "IX_PoolGames_Status",
                table: "PoolGames",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PoolGames");

            migrationBuilder.DropColumn(
                name: "Coins",
                table: "Users");
        }
    }
}
