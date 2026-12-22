using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Wordfeud : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WordfeudMatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayerA = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayerB = table.Column<Guid>(type: "TEXT", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    GameJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WordfeudMatches", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WordfeudMatches_PlayerA",
                table: "WordfeudMatches",
                column: "PlayerA");

            migrationBuilder.CreateIndex(
                name: "IX_WordfeudMatches_PlayerB",
                table: "WordfeudMatches",
                column: "PlayerB");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WordfeudMatches");
        }
    }
}
