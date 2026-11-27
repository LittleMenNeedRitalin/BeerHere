using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Pings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatorId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StartsAt = table.Column<long>(type: "INTEGER", nullable: false),
                    Message = table.Column<string>(type: "TEXT", maxLength: 280, nullable: true),
                    Audience = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    Venue_Address = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Venue_Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Venue_Position_Latitude = table.Column<double>(type: "REAL", nullable: true),
                    Venue_Position_Longitude = table.Column<double>(type: "REAL", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PingResponses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    RespondedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    PingId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PingResponses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PingResponses_Pings_PingId",
                        column: x => x.PingId,
                        principalTable: "Pings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PingResponses_PingId_UserId",
                table: "PingResponses",
                columns: new[] { "PingId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pings_CreatorId",
                table: "Pings",
                column: "CreatorId");

            migrationBuilder.CreateIndex(
                name: "IX_Pings_StartsAt",
                table: "Pings",
                column: "StartsAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PingResponses");

            migrationBuilder.DropTable(
                name: "Pings");
        }
    }
}
