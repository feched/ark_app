using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeedWorkloadLessonTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Справочник type_lessons уже существует в исходной схеме, но
            // может быть пустым. M14 использует id 1 (Теория) и 2 (Практика).
            migrationBuilder.Sql(
                """
                INSERT INTO type_lessons (id_type_lessons, name_type_lessons)
                VALUES (1, 'Теория'), (2, 'Практика')
                ON CONFLICT (id_type_lessons) DO NOTHING;

                DO $$
                BEGIN
                    IF pg_get_serial_sequence('type_lessons', 'id_type_lessons') IS NOT NULL THEN
                        PERFORM setval(
                            pg_get_serial_sequence('type_lessons', 'id_type_lessons'),
                            GREATEST(COALESCE((SELECT MAX(id_type_lessons) FROM type_lessons), 1), 1),
                            true);
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM type_lessons
                WHERE (id_type_lessons = 1 AND name_type_lessons = 'Теория')
                   OR (id_type_lessons = 2 AND name_type_lessons = 'Практика');
                """);
        }
    }
}
