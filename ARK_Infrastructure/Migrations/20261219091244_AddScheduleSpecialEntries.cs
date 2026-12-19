using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleSpecialEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "schedule_special_entry",
                columns: table => new
                {
                    id_special_entry = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    date_ = table.Column<DateOnly>(type: "date", nullable: false),
                    day_of_week = table.Column<int>(type: "integer", nullable: false),
                    lesson = table.Column<int>(type: "integer", nullable: false),
                    group_ = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    practice_type = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    cabinet = table.Column<int>(type: "integer", nullable: true),
                    semester_number = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedule_special_entry", x => x.id_special_entry);
                    table.ForeignKey(
                        name: "FK_schedule_special_entry_cabinet_cabinet",
                        column: x => x.cabinet,
                        principalTable: "cabinet",
                        principalColumn: "id_cabinet",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_schedule_special_entry_group__group_",
                        column: x => x.group_,
                        principalTable: "group_",
                        principalColumn: "id_group",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_schedule_special_entry_lessons_lesson",
                        column: x => x.lesson,
                        principalTable: "lessons",
                        principalColumn: "id_lessons",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "idx_schedule_special_cabinet_slot",
                table: "schedule_special_entry",
                columns: new[] { "date_", "lesson", "cabinet" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_special_entry_cabinet",
                table: "schedule_special_entry",
                column: "cabinet");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_special_entry_group_",
                table: "schedule_special_entry",
                column: "group_");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_special_entry_lesson",
                table: "schedule_special_entry",
                column: "lesson");

            migrationBuilder.CreateIndex(
                name: "ux_schedule_special_group_slot",
                table: "schedule_special_entry",
                columns: new[] { "date_", "lesson", "group_" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "schedule_special_entry");
        }
    }
}
