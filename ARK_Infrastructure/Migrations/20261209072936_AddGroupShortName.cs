using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGroupShortName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "short_name",
                table: "specialization",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "ux_group_number_year",
                table: "group_",
                columns: new[] { "number_group", "year_admission" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_group_number_year",
                table: "group_");

            migrationBuilder.DropColumn(
                name: "short_name",
                table: "specialization");
        }
    }
}
