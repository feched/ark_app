using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddExamStaffAndReplacements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "discipline",
                table: "schedule_special_entry",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "teacher",
                table: "schedule_special_entry",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "replacement_teacher",
                table: "schedule_entry",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "schedule_special_assistant",
                columns: table => new
                {
                    id_special_assistant = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    special_entry = table.Column<int>(type: "integer", nullable: false),
                    teacher = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedule_special_assistant", x => x.id_special_assistant);
                    table.ForeignKey(
                        name: "FK_schedule_special_assistant_schedule_special_entry_special_e~",
                        column: x => x.special_entry,
                        principalTable: "schedule_special_entry",
                        principalColumn: "id_special_entry",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_schedule_special_assistant_users_teacher",
                        column: x => x.teacher,
                        principalTable: "users",
                        principalColumn: "id_users",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "idx_schedule_special_teacher_date",
                table: "schedule_special_entry",
                columns: new[] { "date_", "teacher" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_special_entry_discipline",
                table: "schedule_special_entry",
                column: "discipline");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_special_entry_teacher",
                table: "schedule_special_entry",
                column: "teacher");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_entry_replacement_teacher",
                table: "schedule_entry",
                column: "replacement_teacher");

            migrationBuilder.CreateIndex(
                name: "idx_schedule_special_assistant_teacher",
                table: "schedule_special_assistant",
                column: "teacher");

            migrationBuilder.CreateIndex(
                name: "ux_schedule_special_assistant_entry_teacher",
                table: "schedule_special_assistant",
                columns: new[] { "special_entry", "teacher" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_schedule_entry_users_replacement_teacher",
                table: "schedule_entry",
                column: "replacement_teacher",
                principalTable: "users",
                principalColumn: "id_users",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_schedule_special_entry_discipline_discipline",
                table: "schedule_special_entry",
                column: "discipline",
                principalTable: "discipline",
                principalColumn: "id_discipline",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_schedule_special_entry_users_teacher",
                table: "schedule_special_entry",
                column: "teacher",
                principalTable: "users",
                principalColumn: "id_users",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_schedule_entry_users_replacement_teacher",
                table: "schedule_entry");

            migrationBuilder.DropForeignKey(
                name: "FK_schedule_special_entry_discipline_discipline",
                table: "schedule_special_entry");

            migrationBuilder.DropForeignKey(
                name: "FK_schedule_special_entry_users_teacher",
                table: "schedule_special_entry");

            migrationBuilder.DropTable(
                name: "schedule_special_assistant");

            migrationBuilder.DropIndex(
                name: "idx_schedule_special_teacher_date",
                table: "schedule_special_entry");

            migrationBuilder.DropIndex(
                name: "IX_schedule_special_entry_discipline",
                table: "schedule_special_entry");

            migrationBuilder.DropIndex(
                name: "IX_schedule_special_entry_teacher",
                table: "schedule_special_entry");

            migrationBuilder.DropIndex(
                name: "IX_schedule_entry_replacement_teacher",
                table: "schedule_entry");

            migrationBuilder.DropColumn(
                name: "discipline",
                table: "schedule_special_entry");

            migrationBuilder.DropColumn(
                name: "teacher",
                table: "schedule_special_entry");

            migrationBuilder.DropColumn(
                name: "replacement_teacher",
                table: "schedule_entry");
        }
    }
}
