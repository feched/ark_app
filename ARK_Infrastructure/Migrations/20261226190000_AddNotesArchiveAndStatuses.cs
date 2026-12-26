using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNotesArchiveAndStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Статус 2 — «Выполнено»: уведомление уходит в архив.
            // Справочник status_note может отсутствовать при чистой установке,
            // поэтому операции безопасны и для существующей базы, и для новой.
            migrationBuilder.Sql(
                "INSERT INTO status_note (id_status_note, name_status_note) " +
                "VALUES (0, 'Не прочитано'), (1, 'Прочитано'), (2, 'Выполнено') " +
                "ON CONFLICT (id_status_note) DO NOTHING;" +
                "SELECT setval(pg_get_serial_sequence('status_note', 'id_status_note'), " +
                "GREATEST((SELECT COALESCE(MAX(id_status_note), 0) FROM status_note), 2));");

            migrationBuilder.AddColumn<DateTime>(
                name: "completed_at",
                table: "note",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "completed_by",
                table: "note",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "note",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "lesson_date",
                table: "note",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lesson_number",
                table: "note",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "group_name",
                table: "note",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "completed_at",
                table: "note");

            migrationBuilder.DropColumn(
                name: "completed_by",
                table: "note");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "note");

            migrationBuilder.DropColumn(
                name: "lesson_date",
                table: "note");

            migrationBuilder.DropColumn(
                name: "lesson_number",
                table: "note");

            migrationBuilder.DropColumn(
                name: "group_name",
                table: "note");
        }
    }
}
