using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChessGames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ChessGames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WhiteId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BlackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ChallengerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Result = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    End = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    InitialSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    IncrementSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    PerMove = table.Column<bool>(type: "INTEGER", nullable: false),
                    Fen = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Moves = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: false),
                    WhiteMs = table.Column<long>(type: "INTEGER", nullable: false),
                    BlackMs = table.Column<long>(type: "INTEGER", nullable: false),
                    ClockAt = table.Column<long>(type: "INTEGER", nullable: false),
                    DrawOfferedBy = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChessGames", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChessGames_BlackId",
                table: "ChessGames",
                column: "BlackId");

            migrationBuilder.CreateIndex(
                name: "IX_ChessGames_Status",
                table: "ChessGames",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_ChessGames_WhiteId",
                table: "ChessGames",
                column: "WhiteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChessGames");
        }
    }
}
