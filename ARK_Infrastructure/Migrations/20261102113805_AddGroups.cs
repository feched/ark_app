using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "corpus",
                columns: table => new
                {
                    id_corpus = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name_corpus = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_corpus", x => x.id_corpus);
                });

            migrationBuilder.CreateTable(
                name: "course",
                columns: table => new
                {
                    id_course = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name_course = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_course", x => x.id_course);
                });

            migrationBuilder.CreateTable(
                name: "specialization",
                columns: table => new
                {
                    id_specialization = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code_specialization = table.Column<string>(type: "text", nullable: false),
                    name_specialization = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_specialization", x => x.id_specialization);
                });

            migrationBuilder.CreateTable(
                name: "group_",
                columns: table => new
                {
                    id_group = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    corpus = table.Column<int>(type: "integer", nullable: false),
                    specialization = table.Column<int>(type: "integer", nullable: false),
                    course = table.Column<int>(type: "integer", nullable: false),
                    number_group = table.Column<string>(type: "text", nullable: false),
                    year_admission = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_", x => x.id_group);
                    table.ForeignKey(
                        name: "FK_group__corpus_corpus",
                        column: x => x.corpus,
                        principalTable: "corpus",
                        principalColumn: "id_corpus",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_group__course_course",
                        column: x => x.course,
                        principalTable: "course",
                        principalColumn: "id_course",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_group__specialization_specialization",
                        column: x => x.specialization,
                        principalTable: "specialization",
                        principalColumn: "id_specialization",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_group__corpus",
                table: "group_",
                column: "corpus");

            migrationBuilder.CreateIndex(
                name: "IX_group__course",
                table: "group_",
                column: "course");

            migrationBuilder.CreateIndex(
                name: "IX_group__specialization",
                table: "group_",
                column: "specialization");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "group_");

            migrationBuilder.DropTable(
                name: "corpus");

            migrationBuilder.DropTable(
                name: "course");

            migrationBuilder.DropTable(
                name: "specialization");
        }
    }
}
