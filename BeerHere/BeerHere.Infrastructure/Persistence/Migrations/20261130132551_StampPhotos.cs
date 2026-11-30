using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StampPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PingId",
                table: "BarStamps",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StampPhotos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Data = table.Column<byte[]>(type: "BLOB", nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StampPhotos", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StampPhotos_PingId",
                table: "StampPhotos",
                column: "PingId");

            migrationBuilder.CreateIndex(
                name: "IX_StampPhotos_UserId",
                table: "StampPhotos",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StampPhotos");

            migrationBuilder.DropColumn(
                name: "PingId",
                table: "BarStamps");
        }
    }
}
