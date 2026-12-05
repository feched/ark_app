-- ============================================================
-- АИС «Электронное расписание колледжа» (EduCore)
-- Демонстрационные данные модуля расписания.
--
-- ВНИМАНИЕ: dev-only. Создаёт преподавателей, кабинеты,
-- дисциплины и заполняет недельную сетку для групп корпуса 1.
-- Пароль преподавателей — Passw0rd!, как у остальных демо-ролей.
--
-- Требования:
--   1. Применить миграции (таблицы lessons, schedule_entry).
--   2. Выполнить scripts/seed_demo_users.sql (роли и группы).
--   3. Выполнить scripts/seed_bell_schedule.sql (звонки).
--
-- Применение:
--   psql -U postgres -d ark_db -f scripts/seed_schedule_demo.sql
-- ============================================================

\set demo_hash '$2a$11$nZ/nOcpDD04aOU8oQr3EvOS5EDloszfKLmyy2Y655ap0dQjPh6Ta.'

-- Дополнительные преподаватели (по одному на группу корпуса 1).
INSERT INTO users (id_role, last_name, first_name, patronymic, email, login, pass_hash, created_at)
SELECT r.id_role, v.last_name, v.first_name, v.patronymic,
       v.login || '@example.local', v.login, :'demo_hash', now()
FROM roles r
CROSS JOIN (VALUES
    ('teacher2', 'Иванова', 'Елена', 'Александровна'),
    ('teacher3', 'Петров', 'Андрей', 'Викторович'),
    ('teacher4', 'Соколова', 'Мария', 'Сергеевна'),
    ('teacher5', 'Орлов', 'Дмитрий', 'Игоревич'),
    ('teacher6', 'Смирнова', 'Ольга', 'Николаевна'),
    ('teacher7', 'Кузнецов', 'Илья', 'Павлович')
) AS v(login, last_name, first_name, patronymic)
WHERE r.name_role = 'Teacher'
ON CONFLICT (login) DO UPDATE
SET id_role = EXCLUDED.id_role,
    last_name = EXCLUDED.last_name,
    first_name = EXCLUDED.first_name,
    patronymic = EXCLUDED.patronymic;

-- Тип кабинета (если справочник пуст).
INSERT INTO type_cabinet (name_type_cabinet)
SELECT 'Лекционная'
WHERE NOT EXISTS (SELECT 1 FROM type_cabinet WHERE name_type_cabinet = 'Лекционная');

-- Кабинеты корпуса 1.
INSERT INTO cabinet (num_cab, corpus, type_cabinet)
SELECT v.num_cab, c.id_corpus, t.id_type_cabinet
FROM (VALUES ('214'), ('308'), ('212'), ('216'), ('312'), ('218'), ('220')) AS v(num_cab)
CROSS JOIN corpus c
LEFT JOIN type_cabinet t ON t.name_type_cabinet = 'Лекционная'
WHERE c.name_corpus = 'Отделение Метрополитена'
  AND NOT EXISTS (
      SELECT 1 FROM cabinet x WHERE x.num_cab = v.num_cab AND x.corpus = c.id_corpus
  );

-- Дисциплины.
INSERT INTO discipline (name_discipline)
SELECT v.name_discipline
FROM (VALUES
    ('Информатика'),
    ('История'),
    ('Физика'),
    ('Английский язык'),
    ('Физкультура')
) AS v(name_discipline)
WHERE NOT EXISTS (
    SELECT 1 FROM discipline d WHERE d.name_discipline = v.name_discipline
);

-- Недельная сетка: 5 дней × 5 уроков × 7 групп корпуса 1.
-- Каждая группа закреплена за своим преподавателем и кабинетом,
-- поэтому демо-данные не содержат накладок.
WITH groups_ranked AS (
    SELECT id_group, row_number() OVER (ORDER BY id_group) AS rn
    FROM group_
    WHERE corpus = (SELECT id_corpus FROM corpus WHERE name_corpus = 'Отделение Метрополитена')
),
teachers_ranked AS (
    SELECT id_users, row_number() OVER (ORDER BY login) AS rn
    FROM users
    WHERE login IN ('teacher', 'teacher2', 'teacher3', 'teacher4', 'teacher5', 'teacher6', 'teacher7')
),
cabinets_ranked AS (
    SELECT id_cabinet, row_number() OVER (ORDER BY id_cabinet) AS rn
    FROM cabinet
    WHERE corpus = (SELECT id_corpus FROM corpus WHERE name_corpus = 'Отделение Метрополитена')
)
INSERT INTO schedule_entry (day_of_week, lesson, group_, teacher, cabinet, discipline, created_at)
SELECT d.day, l.id_lessons, g.id_group, t.id_users, c.id_cabinet, disc.id_discipline, now()
FROM generate_series(1, 5) AS d(day)
CROSS JOIN (
    SELECT id_lessons, number_lessons
    FROM lessons
    WHERE corpus = (SELECT id_corpus FROM corpus WHERE name_corpus = 'Отделение Метрополитена')
      AND number_lessons ~ '^[1-5]$'
) AS l
CROSS JOIN groups_ranked g
JOIN teachers_ranked t ON t.rn = g.rn
JOIN cabinets_ranked c ON c.rn = g.rn
CROSS JOIN LATERAL (
    SELECT id_discipline
    FROM discipline
    ORDER BY id_discipline
    OFFSET ((g.rn + l.number_lessons::int - 2) % 5)
    LIMIT 1
) AS disc
ON CONFLICT (day_of_week, lesson, group_) DO NOTHING;
