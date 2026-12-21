using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeerHere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DachshundTheme : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DachshundTheme",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // one-time start: Lizbeth gets the look from the beginning (only when exactly one person has that name; later it is the owner's choice, by id)
            migrationBuilder.Sql("UPDATE Users SET DachshundTheme = 1 WHERE LOWER(DisplayName) IN ('lizbeth', 'lisbeth') AND (SELECT COUNT(*) FROM Users u2 WHERE LOWER(u2.DisplayName) IN ('lizbeth', 'lisbeth')) = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DachshundTheme",
                table: "Users");
        }
    }
}
