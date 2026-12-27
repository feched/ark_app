using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRoleAlias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "alias",
                table: "roles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            // Русские псевдонимы для уже существующих ролей.
            migrationBuilder.Sql("UPDATE roles SET alias = 'Методист' WHERE name_role = 'Methodologist' AND alias IS NULL;");
            migrationBuilder.Sql("UPDATE roles SET alias = 'Преподаватель' WHERE name_role = 'Teacher' AND alias IS NULL;");
            migrationBuilder.Sql("UPDATE roles SET alias = 'Студент' WHERE name_role = 'Student' AND alias IS NULL;");
            migrationBuilder.Sql("UPDATE roles SET alias = 'Администратор' WHERE name_role = 'Admin' AND alias IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "alias",
                table: "roles");
        }
    }
}
