-- ============================================================
-- АИС «Электронное расписание колледжа» (EduCore)
-- Демонстрационные учётные записи для локальной разработки.
--
-- ВНИМАНИЕ: это dev-only данные. Пароль у всех учётных записей
-- одинаковый (Passw0rd!) и известен из репозитория. Не используйте
-- этот скрипт на общих стендах и в продуктивной среде.
--
-- Требования:
--   1. Применить миграции (создают users, roles, user_session).
--
-- Применение:
--   psql -U postgres -d ark_db -f scripts/seed_demo_users.sql
-- ============================================================

-- Базовый набор ролей (идемпотентно).
INSERT INTO roles (name_role, description)
SELECT 'Methodologist', 'Методист учебной части'
WHERE NOT EXISTS (SELECT 1 FROM roles WHERE name_role = 'Methodologist');

INSERT INTO roles (name_role, description)
SELECT 'Teacher', 'Преподаватель'
WHERE NOT EXISTS (SELECT 1 FROM roles WHERE name_role = 'Teacher');

INSERT INTO roles (name_role, description)
SELECT 'Student', 'Студент'
WHERE NOT EXISTS (SELECT 1 FROM roles WHERE name_role = 'Student');

INSERT INTO roles (name_role, description)
SELECT 'Admin', 'Администратор системы'
WHERE NOT EXISTS (SELECT 1 FROM roles WHERE name_role = 'Admin');

-- BCrypt-хэш для пароля Passw0rd!
-- Сгенерирован BCrypt.Net-Next (cost 11).
\set demo_hash '$2a$11$nZ/nOcpDD04aOU8oQr3EvOS5EDloszfKLmyy2Y655ap0dQjPh6Ta.'

INSERT INTO users (id_role, last_name, first_name, patronymic, email, login, pass_hash, created_at)
SELECT r.id_role, 'Тестов', 'Методист', 'Методистович', 'methodist@example.local', 'methodist', :'demo_hash', now()
FROM roles r WHERE r.name_role = 'Methodologist'
ON CONFLICT (login) DO UPDATE
SET pass_hash = EXCLUDED.pass_hash,
    id_role = EXCLUDED.id_role,
    last_name = EXCLUDED.last_name,
    first_name = EXCLUDED.first_name,
    patronymic = EXCLUDED.patronymic,
    email = EXCLUDED.email;

INSERT INTO users (id_role, last_name, first_name, patronymic, email, login, pass_hash, created_at)
SELECT r.id_role, 'Петров', 'Пётр', 'Петрович', 'teacher@example.local', 'teacher', :'demo_hash', now()
FROM roles r WHERE r.name_role = 'Teacher'
ON CONFLICT (login) DO UPDATE
SET pass_hash = EXCLUDED.pass_hash,
    id_role = EXCLUDED.id_role,
    last_name = EXCLUDED.last_name,
    first_name = EXCLUDED.first_name,
    patronymic = EXCLUDED.patronymic,
    email = EXCLUDED.email;

INSERT INTO users (id_role, last_name, first_name, patronymic, email, login, pass_hash, created_at)
SELECT r.id_role, 'Иванов', 'Иван', 'Иванович', 'student@example.local', 'student', :'demo_hash', now()
FROM roles r WHERE r.name_role = 'Student'
ON CONFLICT (login) DO UPDATE
SET pass_hash = EXCLUDED.pass_hash,
    id_role = EXCLUDED.id_role,
    last_name = EXCLUDED.last_name,
    first_name = EXCLUDED.first_name,
    patronymic = EXCLUDED.patronymic,
    email = EXCLUDED.email;

INSERT INTO users (id_role, last_name, first_name, patronymic, email, login, pass_hash, created_at)
SELECT r.id_role, 'Админов', 'Админ', 'Админович', 'admin@example.local', 'admin', :'demo_hash', now()
FROM roles r WHERE r.name_role = 'Admin'
ON CONFLICT (login) DO UPDATE
SET pass_hash = EXCLUDED.pass_hash,
    id_role = EXCLUDED.id_role,
    last_name = EXCLUDED.last_name,
    first_name = EXCLUDED.first_name,
    patronymic = EXCLUDED.patronymic,
    email = EXCLUDED.email;
