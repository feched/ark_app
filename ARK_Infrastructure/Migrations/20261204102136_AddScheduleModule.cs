using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <summary>
    /// Модуль расписания. Таблица lessons уже существует в исходной схеме БД
    /// (в неё добавлена привязка к корпусу), поэтому миграция идемпотентна:
    /// на чистой базе создаёт таблицы, на существующей — только недостающие
    /// объекты. Данные звонков и демо-расписание добавляются скриптами.
    /// </summary>
    public partial class AddScheduleModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Звонки: номер урока и время, свои для каждого корпуса.
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS lessons (
    id_lessons      serial PRIMARY KEY,
    number_lessons  varchar(12),
    time_start      time without time zone,
    time_end        time without time zone,
    corpus          integer NOT NULL
);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'lessons_corpus_fkey'
    ) THEN
        ALTER TABLE lessons
            ADD CONSTRAINT lessons_corpus_fkey
            FOREIGN KEY (corpus) REFERENCES corpus(id_corpus);
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_lessons_corpus ON lessons(corpus);
CREATE UNIQUE INDEX IF NOT EXISTS ux_lessons_corpus_number
    ON lessons(corpus, number_lessons);
");

            // Конкретный урок в недельной сетке.
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS schedule_entry (
    id_entry    serial PRIMARY KEY,
    day_of_week integer NOT NULL,
    lesson      integer NOT NULL,
    group_      integer NOT NULL,
    teacher     integer NOT NULL,
    cabinet     integer NOT NULL,
    discipline  integer NOT NULL,
    created_at  timestamp without time zone NOT NULL DEFAULT now(),
    updated_at  timestamp without time zone NULL
);

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'schedule_entry_lesson_fkey') THEN
        ALTER TABLE schedule_entry ADD CONSTRAINT schedule_entry_lesson_fkey
            FOREIGN KEY (lesson) REFERENCES lessons(id_lessons);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'schedule_entry_group_fkey') THEN
        ALTER TABLE schedule_entry ADD CONSTRAINT schedule_entry_group_fkey
            FOREIGN KEY (group_) REFERENCES group_(id_group);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'schedule_entry_teacher_fkey') THEN
        ALTER TABLE schedule_entry ADD CONSTRAINT schedule_entry_teacher_fkey
            FOREIGN KEY (teacher) REFERENCES users(id_users);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'schedule_entry_cabinet_fkey') THEN
        ALTER TABLE schedule_entry ADD CONSTRAINT schedule_entry_cabinet_fkey
            FOREIGN KEY (cabinet) REFERENCES cabinet(id_cabinet);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'schedule_entry_discipline_fkey') THEN
        ALTER TABLE schedule_entry ADD CONSTRAINT schedule_entry_discipline_fkey
            FOREIGN KEY (discipline) REFERENCES discipline(id_discipline);
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS ux_schedule_entry_group_slot
    ON schedule_entry(day_of_week, lesson, group_);
CREATE INDEX IF NOT EXISTS idx_schedule_entry_teacher_slot
    ON schedule_entry(day_of_week, lesson, teacher);
CREATE INDEX IF NOT EXISTS idx_schedule_entry_cabinet_slot
    ON schedule_entry(day_of_week, lesson, cabinet);
CREATE INDEX IF NOT EXISTS ix_schedule_entry_group_
    ON schedule_entry(group_);
CREATE INDEX IF NOT EXISTS ix_schedule_entry_lesson
    ON schedule_entry(lesson);
CREATE INDEX IF NOT EXISTS ix_schedule_entry_teacher
    ON schedule_entry(teacher);
CREATE INDEX IF NOT EXISTS ix_schedule_entry_cabinet
    ON schedule_entry(cabinet);
CREATE INDEX IF NOT EXISTS ix_schedule_entry_discipline
    ON schedule_entry(discipline);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS schedule_entry;");

            // lessons существовала до этой миграции (в исходной схеме),
            // поэтому не удаляем её и не теряем данные звонков.
        }
    }
}
