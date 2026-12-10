using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SprayDuels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SprayDuels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ChallengerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OpponentId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Stake = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    FinishedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    ChallengerItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ChallengerWeapon = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    ChallengerFloat = table.Column<double>(type: "REAL", nullable: false),
                    OpponentItemId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OpponentWeapon = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    OpponentFloat = table.Column<double>(type: "REAL", nullable: true),
                    ChallengerHits = table.Column<string>(type: "TEXT", maxLength: 1200, nullable: true),
                    OpponentHits = table.Column<string>(type: "TEXT", maxLength: 1200, nullable: true),
                    ChallengerScore = table.Column<double>(type: "REAL", nullable: true),
                    OpponentScore = table.Column<double>(type: "REAL", nullable: true),
                    WinnerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Draw = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SprayDuels", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SprayDuels_ChallengerId",
                table: "SprayDuels",
                column: "ChallengerId");

            migrationBuilder.CreateIndex(
                name: "IX_SprayDuels_OpponentId",
                table: "SprayDuels",
                column: "OpponentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SprayDuels");
        }
    }
}
