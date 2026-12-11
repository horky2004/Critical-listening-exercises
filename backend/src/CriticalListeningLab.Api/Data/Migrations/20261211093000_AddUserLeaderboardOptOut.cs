using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CriticalListeningLab.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUserLeaderboardOptOut : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "show_on_leaderboard",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "show_on_leaderboard",
                table: "users");
        }
    }
}
