using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CriticalListeningLab.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentFeedback : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "student_feedbacks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category = table.Column<int>(type: "integer", nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    page_path = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    is_resolved = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_student_feedbacks", x => x.id);
                    table.ForeignKey(
                        name: "fk_student_feedbacks_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_student_feedbacks_created_at",
                table: "student_feedbacks",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_student_feedbacks_is_resolved",
                table: "student_feedbacks",
                column: "is_resolved");

            migrationBuilder.CreateIndex(
                name: "ix_student_feedbacks_user_id",
                table: "student_feedbacks",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "student_feedbacks");
        }
    }
}
