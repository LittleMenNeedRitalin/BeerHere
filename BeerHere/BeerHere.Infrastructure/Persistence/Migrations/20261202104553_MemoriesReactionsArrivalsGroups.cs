using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MemoriesReactionsArrivalsGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "Thumb",
                table: "StampPhotos",
                type: "BLOB",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FriendGroups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FriendGroups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PingArrivals",
                columns: table => new
                {
                    PingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                    At = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PingArrivals", x => new { x.PingId, x.UserId });
                });

            migrationBuilder.CreateTable(
                name: "StampReactions",
                columns: table => new
                {
                    StampId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Emoji = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StampReactions", x => new { x.StampId, x.UserId });
                });

            migrationBuilder.CreateTable(
                name: "FriendGroupMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    GroupId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FriendGroupMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FriendGroupMembers_FriendGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FriendGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FriendGroupMembers_GroupId_UserId",
                table: "FriendGroupMembers",
                columns: new[] { "GroupId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FriendGroups_OwnerId",
                table: "FriendGroups",
                column: "OwnerId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FriendGroupMembers");

            migrationBuilder.DropTable(
                name: "PingArrivals");

            migrationBuilder.DropTable(
                name: "StampReactions");

            migrationBuilder.DropTable(
                name: "FriendGroups");

            migrationBuilder.DropColumn(
                name: "Thumb",
                table: "StampPhotos");
        }
    }
}
