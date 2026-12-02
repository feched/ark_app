using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AlignCabinetSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "description",
                table: "cabinet");

            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "corpus",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "corpus",
                table: "cabinet",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "type_cabinet",
                table: "cabinet",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "type_cabinet",
                columns: table => new
                {
                    id_type_cabinet = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name_type_cabinet = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_type_cabinet", x => x.id_type_cabinet);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cabinet_corpus",
                table: "cabinet",
                column: "corpus");

            migrationBuilder.CreateIndex(
                name: "IX_cabinet_type_cabinet",
                table: "cabinet",
                column: "type_cabinet");

            migrationBuilder.AddForeignKey(
                name: "FK_cabinet_corpus_corpus",
                table: "cabinet",
                column: "corpus",
                principalTable: "corpus",
                principalColumn: "id_corpus");

            migrationBuilder.AddForeignKey(
                name: "FK_cabinet_type_cabinet_type_cabinet",
                table: "cabinet",
                column: "type_cabinet",
                principalTable: "type_cabinet",
                principalColumn: "id_type_cabinet");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_cabinet_corpus_corpus",
                table: "cabinet");

            migrationBuilder.DropForeignKey(
                name: "FK_cabinet_type_cabinet_type_cabinet",
                table: "cabinet");

            migrationBuilder.DropTable(
                name: "type_cabinet");

            migrationBuilder.DropIndex(
                name: "IX_cabinet_corpus",
                table: "cabinet");

            migrationBuilder.DropIndex(
                name: "IX_cabinet_type_cabinet",
                table: "cabinet");

            migrationBuilder.DropColumn(
                name: "description",
                table: "corpus");

            migrationBuilder.DropColumn(
                name: "corpus",
                table: "cabinet");

            migrationBuilder.DropColumn(
                name: "type_cabinet",
                table: "cabinet");

            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "cabinet",
                type: "text",
                nullable: true);
        }
    }
}
