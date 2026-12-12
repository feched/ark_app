using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleDatesAndWorkload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "idx_schedule_entry_cabinet_slot",
                table: "schedule_entry");

            migrationBuilder.DropIndex(
                name: "idx_schedule_entry_teacher_slot",
                table: "schedule_entry");

            migrationBuilder.DropIndex(
                name: "ux_schedule_entry_group_slot",
                table: "schedule_entry");

            migrationBuilder.AddColumn<DateOnly>(
                name: "date_",
                table: "schedule_entry",
                type: "date",
                nullable: true);

            // Старые записи хранили только день недели — раскладываем их на
            // текущую календарную неделю, чтобы расписание не потерялось.
            migrationBuilder.Sql(
                "UPDATE schedule_entry SET date_ = " +
                "(date_trunc('week', now())::date + (day_of_week - 1)) " +
                "WHERE date_ IS NULL;");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "date_",
                table: "schedule_entry",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            // Таблица workload уже существует в исходной схеме БД.
            // Добавляем только недостающую ссылку на дисциплину.
            migrationBuilder.AddColumn<int>(
                name: "discipline",
                table: "workload",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_schedule_entry_cabinet_slot",
                table: "schedule_entry",
                columns: new[] { "date_", "lesson", "cabinet" });

            migrationBuilder.CreateIndex(
                name: "idx_schedule_entry_teacher_slot",
                table: "schedule_entry",
                columns: new[] { "date_", "lesson", "teacher" });

            migrationBuilder.CreateIndex(
                name: "ux_schedule_entry_group_slot",
                table: "schedule_entry",
                columns: new[] { "date_", "lesson", "group_", "semester_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_workload_teacher_discipline",
                table: "workload",
                columns: new[] { "users", "discipline" });

            migrationBuilder.CreateIndex(
                name: "IX_workload_discipline",
                table: "workload",
                column: "discipline");

            migrationBuilder.AddForeignKey(
                name: "FK_workload_discipline_discipline",
                table: "workload",
                column: "discipline",
                principalTable: "discipline",
                principalColumn: "id_discipline",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Таблица workload существовала до этой миграции — удаляем только
            // добавленную ссылку на дисциплину.
            migrationBuilder.DropForeignKey(
                name: "FK_workload_discipline_discipline",
                table: "workload");

            migrationBuilder.DropIndex(
                name: "idx_workload_teacher_discipline",
                table: "workload");

            migrationBuilder.DropIndex(
                name: "IX_workload_discipline",
                table: "workload");

            migrationBuilder.DropColumn(
                name: "discipline",
                table: "workload");

            migrationBuilder.DropIndex(
                name: "idx_schedule_entry_cabinet_slot",
                table: "schedule_entry");

            migrationBuilder.DropIndex(
                name: "idx_schedule_entry_teacher_slot",
                table: "schedule_entry");

            migrationBuilder.DropIndex(
                name: "ux_schedule_entry_group_slot",
                table: "schedule_entry");

            migrationBuilder.DropColumn(
                name: "date_",
                table: "schedule_entry");

            migrationBuilder.CreateIndex(
                name: "idx_schedule_entry_cabinet_slot",
                table: "schedule_entry",
                columns: new[] { "day_of_week", "lesson", "cabinet" });

            migrationBuilder.CreateIndex(
                name: "idx_schedule_entry_teacher_slot",
                table: "schedule_entry",
                columns: new[] { "day_of_week", "lesson", "teacher" });

            migrationBuilder.CreateIndex(
                name: "ux_schedule_entry_group_slot",
                table: "schedule_entry",
                columns: new[] { "day_of_week", "lesson", "group_", "semester_number" },
                unique: true);
        }
    }
}
