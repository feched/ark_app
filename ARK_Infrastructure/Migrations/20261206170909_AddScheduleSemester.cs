using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleSemester : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Семестр нужен и для выбора сетки, и для контроля часов.
            // Старые уроки относятся к первому семестру.
            migrationBuilder.Sql(@"
ALTER TABLE schedule_entry
    ADD COLUMN IF NOT EXISTS semester_number integer NOT NULL DEFAULT 1;

DROP INDEX IF EXISTS ux_schedule_entry_group_slot;

CREATE UNIQUE INDEX IF NOT EXISTS ux_schedule_entry_group_slot
    ON schedule_entry(day_of_week, lesson, group_, semester_number);

CREATE INDEX IF NOT EXISTS idx_schedule_entry_group_discipline_semester
    ON schedule_entry(group_, discipline, semester_number);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP INDEX IF EXISTS idx_schedule_entry_group_discipline_semester;
DROP INDEX IF EXISTS ux_schedule_entry_group_slot;

CREATE UNIQUE INDEX IF NOT EXISTS ux_schedule_entry_group_slot
    ON schedule_entry(day_of_week, lesson, group_);

ALTER TABLE schedule_entry
    DROP COLUMN IF EXISTS semester_number;
");
        }
    }
}
