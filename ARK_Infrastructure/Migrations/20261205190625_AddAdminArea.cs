using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <summary>
    /// Административный модуль M3: нормализованный учебный план.
    /// Таблица curriculum уже существует в исходной схеме как плоский список
    /// «дисциплина + семестр + часы», поэтому миграция идемпотентна: на
    /// существующей базе она превращает её в заголовок плана, на чистой —
    /// создаёт сразу в целевом виде. Строки плана и часы по семестрам
    /// вынесены в curriculum_item и semester_load.
    /// </summary>
    public partial class AddAdminArea : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Заголовок учебного плана.
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS curriculum (
    id_curriculum serial PRIMARY KEY,
    specialization integer,
    year integer NOT NULL DEFAULT 0,
    name varchar(256),
    created_at timestamp without time zone NOT NULL DEFAULT now()
);

ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS specialization integer;
ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS year integer NOT NULL DEFAULT 0;
ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS name varchar(256);
ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS created_at timestamp without time zone NOT NULL DEFAULT now();

-- Старая плоская схема хранила дисциплину и часы прямо в curriculum.
ALTER TABLE curriculum DROP CONSTRAINT IF EXISTS curriculum_corpus_fkey;
ALTER TABLE curriculum DROP CONSTRAINT IF EXISTS curriculum_course_fkey;
ALTER TABLE curriculum DROP CONSTRAINT IF EXISTS curriculum_discipline_fkey;
ALTER TABLE curriculum DROP COLUMN IF EXISTS corpus;
ALTER TABLE curriculum DROP COLUMN IF EXISTS course;
ALTER TABLE curriculum DROP COLUMN IF EXISTS discipline;
ALTER TABLE curriculum DROP COLUMN IF EXISTS semester_number;
ALTER TABLE curriculum DROP COLUMN IF EXISTS quantity_hours;

UPDATE curriculum SET specialization = 0 WHERE specialization IS NULL;
ALTER TABLE curriculum ALTER COLUMN specialization SET NOT NULL;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'curriculum_specialization_fkey'
    ) THEN
        ALTER TABLE curriculum
            ADD CONSTRAINT curriculum_specialization_fkey
            FOREIGN KEY (specialization) REFERENCES specialization(id_specialization);
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_curriculum_specialization_year
    ON curriculum(specialization, year);
");

            // Строка учебного плана.
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS curriculum_item (
    id_curriculum_item serial PRIMARY KEY,
    curriculum integer NOT NULL,
    discipline integer NOT NULL,
    idx integer NOT NULL
);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'curriculum_item_curriculum_fkey'
    ) THEN
        ALTER TABLE curriculum_item
            ADD CONSTRAINT curriculum_item_curriculum_fkey
            FOREIGN KEY (curriculum) REFERENCES curriculum(id_curriculum);
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'curriculum_item_discipline_fkey'
    ) THEN
        ALTER TABLE curriculum_item
            ADD CONSTRAINT curriculum_item_discipline_fkey
            FOREIGN KEY (discipline) REFERENCES discipline(id_discipline);
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS ux_curriculum_item_index
    ON curriculum_item(curriculum, idx);
CREATE INDEX IF NOT EXISTS ix_curriculum_item_discipline
    ON curriculum_item(discipline);
");

            // Часы дисциплины по семестрам.
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS semester_load (
    id_semester_load serial PRIMARY KEY,
    curriculum_item integer NOT NULL,
    semester_number integer NOT NULL,
    hours integer NOT NULL DEFAULT 0
);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'semester_load_curriculum_item_fkey'
    ) THEN
        ALTER TABLE semester_load
            ADD CONSTRAINT semester_load_curriculum_item_fkey
            FOREIGN KEY (curriculum_item) REFERENCES curriculum_item(id_curriculum_item);
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS ux_semester_load_item_semester
    ON semester_load(curriculum_item, semester_number);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS semester_load;");
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS curriculum_item;");
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ux_curriculum_item_index;");
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ix_curriculum_item_discipline;");
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS idx_curriculum_specialization_year;");

            // Возвращаем исходную плоскую схему curriculum, не удаляя таблицу.
            migrationBuilder.Sql(@"
ALTER TABLE curriculum DROP COLUMN IF EXISTS name;
ALTER TABLE curriculum DROP COLUMN IF EXISTS year;
ALTER TABLE curriculum DROP COLUMN IF EXISTS created_at;
ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS corpus integer;
ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS course integer;
ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS discipline integer;
ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS semester_number integer;
ALTER TABLE curriculum ADD COLUMN IF NOT EXISTS quantity_hours integer;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'curriculum_corpus_fkey') THEN
        ALTER TABLE curriculum ADD CONSTRAINT curriculum_corpus_fkey
            FOREIGN KEY (corpus) REFERENCES corpus(id_corpus);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'curriculum_course_fkey') THEN
        ALTER TABLE curriculum ADD CONSTRAINT curriculum_course_fkey
            FOREIGN KEY (course) REFERENCES course(id_course);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'curriculum_discipline_fkey') THEN
        ALTER TABLE curriculum ADD CONSTRAINT curriculum_discipline_fkey
            FOREIGN KEY (discipline) REFERENCES discipline(id_discipline);
    END IF;
END $$;
");
        }
    }
}
