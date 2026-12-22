using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkloadSemesterNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // M15: колонка workload.semester теперь хранит номер семестра
            // (1–12), как schedule_entry.semester_number и
            // curriculum_semester_load.semester_number. Унаследованный FK
            // на пустую таблицу semester(id_semester) больше не подходит.
            migrationBuilder.Sql(
                """
                ALTER TABLE workload
                    DROP CONSTRAINT IF EXISTS workload_semester_fkey;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Восстанавливать FK на semester(id_semester) нельзя: в колонке
            // могут лежать номера семестров, а не идентификаторы строк.
        }
    }
}
