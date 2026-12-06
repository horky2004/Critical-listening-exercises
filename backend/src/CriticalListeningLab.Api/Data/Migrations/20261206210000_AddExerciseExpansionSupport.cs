using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CriticalListeningLab.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExerciseExpansionSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "category",
                table: "audio_assets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "channel_count",
                table: "audio_assets",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<bool>(
                name: "is_pool_eligible",
                table: "audio_assets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "stem_group_key",
                table: "audio_assets",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stem_role",
                table: "audio_assets",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "evaluation_json",
                table: "test_session_questions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reference_locked_at",
                table: "test_session_questions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "student_answer_json",
                table: "test_session_questions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "target_json",
                table: "test_session_questions",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "category",
                table: "audio_assets");

            migrationBuilder.DropColumn(
                name: "channel_count",
                table: "audio_assets");

            migrationBuilder.DropColumn(
                name: "is_pool_eligible",
                table: "audio_assets");

            migrationBuilder.DropColumn(
                name: "stem_group_key",
                table: "audio_assets");

            migrationBuilder.DropColumn(
                name: "stem_role",
                table: "audio_assets");

            migrationBuilder.DropColumn(
                name: "evaluation_json",
                table: "test_session_questions");

            migrationBuilder.DropColumn(
                name: "reference_locked_at",
                table: "test_session_questions");

            migrationBuilder.DropColumn(
                name: "student_answer_json",
                table: "test_session_questions");

            migrationBuilder.DropColumn(
                name: "target_json",
                table: "test_session_questions");
        }
    }
}
