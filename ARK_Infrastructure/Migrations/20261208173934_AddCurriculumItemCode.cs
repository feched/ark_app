using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCurriculumItemCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "curriculum_item",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "code",
                table: "curriculum_item");
        }
    }
}
