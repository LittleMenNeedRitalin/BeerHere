using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InnerCircleFlags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "GothicFromStart",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "InnerCircle",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // One time only: the two people who already had the dookie joke keep it (when the name is unambiguous). From now on the owner decides, by id.
            migrationBuilder.Sql("UPDATE Users SET InnerCircle = 1 WHERE LOWER(DisplayName) IN ('hampusstonemountain', 'bantman') AND (SELECT COUNT(*) FROM Users u2 WHERE LOWER(u2.DisplayName) = LOWER(Users.DisplayName)) = 1;");
            migrationBuilder.Sql("UPDATE Users SET GothicFromStart = 1 WHERE InnerCircle = 1 AND LOWER(DisplayName) = 'hampusstonemountain';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GothicFromStart",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "InnerCircle",
                table: "Users");
        }
    }
}
