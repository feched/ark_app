-- ============================================================
-- АИС «Электронное расписание колледжа» (EduCore)
-- Инициализация таблиц пользователей и ролей.
--
-- Зачем: текущие EF Core-миграции создают справочники, но не
-- создают users/roles, хотя модель и snapshot их содержат.
-- Скрипт идемпотентен и безопасен для повторного запуска.
--
-- Применение:
--   psql -U postgres -d ark_db -f scripts/init_users_roles.sql
-- ============================================================

CREATE TABLE IF NOT EXISTS roles (
    id_role     serial PRIMARY KEY,
    name_role   varchar(256),
    description text
);

CREATE TABLE IF NOT EXISTS users (
    id_users    serial PRIMARY KEY,
    id_role     int REFERENCES roles(id_role),
    last_name   varchar(256),
    first_name  varchar(256),
    patronymic  varchar(256),
    email       varchar(256),
    login       varchar(256) NOT NULL UNIQUE,
    pass_hash   varchar(256),
    created_at  timestamp DEFAULT now()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_users_login ON users(login);
CREATE INDEX IF NOT EXISTS ix_users_role ON users(id_role);

-- Базовый набор ролей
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
