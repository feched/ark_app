using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ARK_Infrastructure.Migrations
{
    /// <summary>
    /// Таблица user_session уже есть в исходной схеме БД. Миграция
    /// дополняет её полями для «Запомнить меня» и ротации refresh-токенов,
    /// а на чистой базе создаёт таблицу целиком.
    /// </summary>
    public partial class AddUserSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // На чистой базе migrations выполняются раньше, чем scripts/init_users_roles.sql,
            // поэтому базовые таблицы создаются здесь же (идемпотентно).
            migrationBuilder.Sql(@"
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
");

            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS user_session (
    id_session          serial PRIMARY KEY,
    user_id             int REFERENCES users(id_users) ON DELETE CASCADE,
    refresh_token_hash  varchar(256) NOT NULL,
    expires_at          timestamp NOT NULL,
    revoked             bool DEFAULT false,
    created_at          timestamp DEFAULT now()
);
");

            migrationBuilder.Sql(@"
ALTER TABLE user_session ADD COLUMN IF NOT EXISTS remember_me bool NOT NULL DEFAULT false;
ALTER TABLE user_session ADD COLUMN IF NOT EXISTS revoked_at timestamp;
ALTER TABLE user_session ADD COLUMN IF NOT EXISTS replaced_by_token_hash text;
ALTER TABLE user_session ALTER COLUMN revoked SET DEFAULT false;
ALTER TABLE user_session ALTER COLUMN created_at SET DEFAULT now();
");

            migrationBuilder.Sql(@"
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_user_session_refresh_token_hash""
    ON user_session (refresh_token_hash);
CREATE INDEX IF NOT EXISTS ""IX_user_session_user_id""
    ON user_session (user_id);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_user_session_user_id"";");
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_user_session_refresh_token_hash"";");
            migrationBuilder.Sql(@"ALTER TABLE user_session DROP COLUMN IF EXISTS replaced_by_token_hash;");
            migrationBuilder.Sql(@"ALTER TABLE user_session DROP COLUMN IF EXISTS revoked_at;");
            migrationBuilder.Sql(@"ALTER TABLE user_session DROP COLUMN IF EXISTS remember_me;");
        }
    }
}
