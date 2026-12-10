using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CriticalListeningLab.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCohortGuidedProgression : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "guided_progression_enabled",
                table: "cohorts",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "guided_progression_enabled",
                table: "cohorts");
        }
    }
}
