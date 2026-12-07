using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SplitDuels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DuelId",
                table: "GSplits",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SplitDuels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    BarId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    BarName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ChallengerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OpponentId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Code = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    FinishedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    ChallengerRatio = table.Column<double>(type: "REAL", nullable: true),
                    OpponentRatio = table.Column<double>(type: "REAL", nullable: true),
                    ChallengerSplitId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OpponentSplitId = table.Column<Guid>(type: "TEXT", nullable: true),
                    WinnerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Draw = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SplitDuels", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SplitDuels_ChallengerId",
                table: "SplitDuels",
                column: "ChallengerId");

            migrationBuilder.CreateIndex(
                name: "IX_SplitDuels_Code",
                table: "SplitDuels",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SplitDuels_OpponentId",
                table: "SplitDuels",
                column: "OpponentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SplitDuels");

            migrationBuilder.DropColumn(
                name: "DuelId",
                table: "GSplits");
        }
    }
}
