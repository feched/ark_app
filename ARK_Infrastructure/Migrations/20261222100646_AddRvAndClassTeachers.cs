using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRvAndClassTeachers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_rv",
                table: "discipline",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "class_teacher",
                columns: table => new
                {
                    id_class_teacher = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    group_ = table.Column<int>(type: "integer", nullable: false),
                    teacher = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_class_teacher", x => x.id_class_teacher);
                    table.ForeignKey(
                        name: "FK_class_teacher_group__group_",
                        column: x => x.group_,
                        principalTable: "group_",
                        principalColumn: "id_group",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_class_teacher_users_teacher",
                        column: x => x.teacher,
                        principalTable: "users",
                        principalColumn: "id_users",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_class_teacher_teacher",
                table: "class_teacher",
                column: "teacher");

            migrationBuilder.CreateIndex(
                name: "ux_class_teacher_group",
                table: "class_teacher",
                column: "group_",
                unique: true);

            // Системная дисциплина «Разговоры о важном» (M17): вне учебного
            // плана и без фиксированной нагрузки. Повторный запуск безопасен.
            migrationBuilder.Sql(
                """
                INSERT INTO discipline (name_discipline, is_rv)
                SELECT 'Разговоры о важном', TRUE
                WHERE NOT EXISTS (
                    SELECT 1 FROM discipline
                    WHERE lower(btrim(name_discipline)) = lower('Разговоры о важном')
                );

                UPDATE discipline SET is_rv = TRUE
                WHERE lower(btrim(name_discipline)) = lower('Разговоры о важном');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "class_teacher");

            migrationBuilder.DropColumn(
                name: "is_rv",
                table: "discipline");
        }
    }
}
