using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSubgroupsSearchAndNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_schedule_entry_group_slot",
                table: "schedule_entry");

            migrationBuilder.AddColumn<int>(
                name: "subgroup",
                table: "schedule_entry",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_split_into_subgroups",
                table: "curriculum_item",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_schedule_entry_subgroup",
                table: "schedule_entry",
                column: "subgroup");

            migrationBuilder.CreateIndex(
                name: "ux_schedule_entry_group_slot",
                table: "schedule_entry",
                columns: new[] { "date_", "lesson", "group_", "subgroup", "semester_number" },
                unique: true);

            // В PostgreSQL NULL-значения не конфликтуют в уникальном индексе,
            // поэтому для занятий всей группы нужен отдельный частичный индекс.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_schedule_entry_group_slot_whole " +
                "ON schedule_entry (date_, lesson, group_, semester_number) " +
                "WHERE subgroup IS NULL;");


            migrationBuilder.AddForeignKey(
                name: "FK_schedule_entry_subgroup_subgroup",
                table: "schedule_entry",
                column: "subgroup",
                principalTable: "subgroup",
                principalColumn: "id_subgroup",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_schedule_entry_subgroup_subgroup",
                table: "schedule_entry");

            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_schedule_entry_group_slot_whole;");

            migrationBuilder.DropIndex(
                name: "IX_schedule_entry_subgroup",
                table: "schedule_entry");

            migrationBuilder.DropIndex(
                name: "ux_schedule_entry_group_slot",
                table: "schedule_entry");

            migrationBuilder.DropColumn(
                name: "subgroup",
                table: "schedule_entry");

            migrationBuilder.DropColumn(
                name: "is_split_into_subgroups",
                table: "curriculum_item");

            migrationBuilder.CreateIndex(
                name: "ux_schedule_entry_group_slot",
                table: "schedule_entry",
                columns: new[] { "date_", "lesson", "group_", "semester_number" },
                unique: true);
        }
    }
}
