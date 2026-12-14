using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTeacherSpecializations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "teacher_specialization",
                columns: table => new
                {
                    id_teacher_specialization = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    users = table.Column<int>(type: "integer", nullable: false),
                    specialization = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_specialization", x => x.id_teacher_specialization);
                    table.ForeignKey(
                        name: "FK_teacher_specialization_specialization_specialization",
                        column: x => x.specialization,
                        principalTable: "specialization",
                        principalColumn: "id_specialization",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_teacher_specialization_users_users",
                        column: x => x.users,
                        principalTable: "users",
                        principalColumn: "id_users",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_teacher_specialization_specialization",
                table: "teacher_specialization",
                column: "specialization");

            migrationBuilder.CreateIndex(
                name: "ux_teacher_specialization",
                table: "teacher_specialization",
                columns: new[] { "users", "specialization" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "teacher_specialization");
        }
    }
}
