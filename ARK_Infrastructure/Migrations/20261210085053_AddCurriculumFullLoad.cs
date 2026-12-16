using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCurriculumFullLoad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // В базе, созданной SQL-скриптами или восстановленной из дампа,
            // имена FK/PK могут отличаться от сгенерированных EF. Удаляем
            // ограничения динамически, чтобы миграция была идемпотентной.
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    fk record;
                BEGIN
                    IF to_regclass('public.semester_load') IS NOT NULL THEN
                        FOR fk IN
                            SELECT conname
                            FROM pg_constraint
                            WHERE conrelid = 'public.semester_load'::regclass
                              AND contype = 'f'
                        LOOP
                            EXECUTE format(
                                'ALTER TABLE public.semester_load DROP CONSTRAINT %I',
                                fk.conname);
                        END LOOP;

                        ALTER TABLE public.semester_load
                            DROP CONSTRAINT IF EXISTS semester_load_pkey;

                        ALTER TABLE public.semester_load
                            RENAME TO curriculum_semester_load;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM pg_indexes
                        WHERE schemaname = 'public'
                          AND indexname = 'ux_semester_load_item_semester')
                    THEN
                        ALTER INDEX public.ux_semester_load_item_semester
                            RENAME TO ux_curriculum_semester_load_item_semester;
                    END IF;
                END $$;
                """);

            migrationBuilder.AddColumn<int>(
                name: "attestation",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "consultations",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "coursework",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "independent_work",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "labs",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "practice",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "theory",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "total_classes",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "total_load",
                table: "curriculum_item",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "total_load",
                table: "curriculum",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_diff_test",
                table: "curriculum_semester_load",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_exam",
                table: "curriculum_semester_load",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_test",
                table: "curriculum_semester_load",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddPrimaryKey(
                name: "PK_curriculum_semester_load",
                table: "curriculum_semester_load",
                column: "id_semester_load");

            migrationBuilder.AddForeignKey(
                name: "FK_curriculum_semester_load_curriculum_item_curriculum_item",
                table: "curriculum_semester_load",
                column: "curriculum_item",
                principalTable: "curriculum_item",
                principalColumn: "id_curriculum_item",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_curriculum_semester_load_curriculum_item_curriculum_item",
                table: "curriculum_semester_load");

            migrationBuilder.DropPrimaryKey(
                name: "PK_curriculum_semester_load",
                table: "curriculum_semester_load");

            migrationBuilder.DropColumn(
                name: "attestation",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "consultations",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "coursework",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "independent_work",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "labs",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "practice",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "theory",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "total_classes",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "total_load",
                table: "curriculum_item");

            migrationBuilder.DropColumn(
                name: "total_load",
                table: "curriculum");

            migrationBuilder.DropColumn(
                name: "is_diff_test",
                table: "curriculum_semester_load");

            migrationBuilder.DropColumn(
                name: "is_exam",
                table: "curriculum_semester_load");

            migrationBuilder.DropColumn(
                name: "is_test",
                table: "curriculum_semester_load");

            migrationBuilder.RenameTable(
                name: "curriculum_semester_load",
                newName: "semester_load");

            migrationBuilder.RenameIndex(
                name: "ux_curriculum_semester_load_item_semester",
                table: "semester_load",
                newName: "ux_semester_load_item_semester");

            migrationBuilder.AddPrimaryKey(
                name: "PK_semester_load",
                table: "semester_load",
                column: "id_semester_load");

            migrationBuilder.AddForeignKey(
                name: "FK_semester_load_curriculum_item_curriculum_item",
                table: "semester_load",
                column: "curriculum_item",
                principalTable: "curriculum_item",
                principalColumn: "id_curriculum_item",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
