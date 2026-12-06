using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAdminRefinements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Таблица subgroup присутствует в исходной схеме, поэтому создание
            // идемпотентно: на существующей базе добавляются только недостающие
            // ограничения, на чистой — создаётся вся таблица.
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS subgroup (
    id_subgroup serial PRIMARY KEY,
    group_ integer,
    num_subgroup varchar(256)
);

ALTER TABLE subgroup ADD COLUMN IF NOT EXISTS group_ integer;
ALTER TABLE subgroup ADD COLUMN IF NOT EXISTS num_subgroup varchar(256);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'subgroup_group__fkey'
    ) AND NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'FK_subgroup_group__group_'
    ) THEN
        ALTER TABLE subgroup
            ADD CONSTRAINT subgroup_group__fkey
            FOREIGN KEY (group_) REFERENCES group_(id_group);
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS ux_subgroup_group_number
    ON subgroup(group_, num_subgroup);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS subgroup;");
        }
    }
}
