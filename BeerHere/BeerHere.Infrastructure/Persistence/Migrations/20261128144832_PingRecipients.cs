using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PingRecipients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PingRecipients",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PingId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PingRecipients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PingRecipients_Pings_PingId",
                        column: x => x.PingId,
                        principalTable: "Pings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PingRecipients_PingId_UserId",
                table: "PingRecipients",
                columns: new[] { "PingId", "UserId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PingRecipients");
        }
    }
}
