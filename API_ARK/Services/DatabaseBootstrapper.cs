using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace API_ARK.Services;

/// <summary>
/// Автоматическая подготовка PostgreSQL при запуске приложения:
/// 1) создаёт базу данных, если её ещё нет (подключение к служебной БД postgres);
/// 2) применяет все EF Core-миграции;
/// 3) добавляет роли, три учётные записи (администратор, методист, преподаватель)
///    и минимальный набор справочников, без которых нельзя создать группу,
///    кабинет и расписание.
/// Все операции идемпотентны: повторный запуск не создаёт дублей.
/// </summary>
public static class DatabaseBootstrapper
{
    public const string AdminLogin = "admin";
    public const string AdminPassword = "Admin2026!";

    public const string MethodistLogin = "methodist";
    public const string MethodistPassword = "Methodist2026!";

    public const string TeacherLogin = "teacher";
    public const string TeacherPassword = "Teacher2026!";

    public static async Task EnsureCreatedAndSeededAsync(
        string connectionString,
        Action<string>? log = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Не задана строка подключения к PostgreSQL.");

        var csb = new NpgsqlConnectionStringBuilder(connectionString);
        var targetDatabase = csb.Database;
        if (string.IsNullOrWhiteSpace(targetDatabase))
        {
            targetDatabase = "edu_core_db";
            csb.Database = targetDatabase;
            connectionString = csb.ConnectionString;
        }

        await EnsureDatabaseExistsAsync(connectionString, targetDatabase, log, cancellationToken);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        await using var db = new AppDbContext(options);

        // Миграции проекта рассчитаны на «унаследованную» схему (часть таблиц
        // в них считается существующей). На совершенно пустой базе надёжнее
        // создать схему по текущей EF-модели, а историю миграций пометить
        // применённой — тогда последующие обновления схемы продолжатся штатно.
        var created = await db.Database.EnsureCreatedAsync(cancellationToken);
        if (created)
        {
            await MarkMigrationsAsAppliedAsync(db, cancellationToken);
            log?.Invoke("Схема БД создана по EF-модели.");
        }
        else
        {
            // Для уже существующей базы догоняем новые миграции (например, roles.alias),
            // чтобы схема соответствовала коду без ручного `dotnet ef database update`.
            await db.Database.MigrateAsync(cancellationToken);
            log?.Invoke("Схема БД уже существует; новые миграции применены.");
        }

        await SeedAsync(db, log, cancellationToken);
    }

    private static async Task EnsureDatabaseExistsAsync(
        string connectionString,
        string targetDatabase,
        Action<string>? log,
        CancellationToken cancellationToken)
    {
        if (string.Equals(targetDatabase, "postgres", StringComparison.OrdinalIgnoreCase))
            return;

        var adminCsb = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Database = "postgres",
            Pooling = false,
            Timeout = 5
        };

        await using var connection = new NpgsqlConnection(adminCsb.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using (var check = new NpgsqlCommand(
                         "SELECT 1 FROM pg_database WHERE datname = @name", connection))
        {
            check.Parameters.AddWithValue("name", targetDatabase);
            var exists = await check.ExecuteScalarAsync(cancellationToken);
            if (exists is not null)
                return;
        }

        var quotedName = "\"" + targetDatabase.Replace("\"", "\"\"") + "\"";
        await using var create = new NpgsqlCommand($"CREATE DATABASE {quotedName}", connection);
        await create.ExecuteNonQueryAsync(cancellationToken);
        log?.Invoke($"Создана база данных {targetDatabase}.");
    }

    private static async Task MarkMigrationsAsAppliedAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                    "MigrationId" character varying(150) NOT NULL,
                    "ProductVersion" character varying(32) NOT NULL,
                    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
                );
                """,
                cancellationToken);

            foreach (var migrationId in db.Database.GetMigrations())
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                     INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                     VALUES ({migrationId}, {"10.0.14"})
                     ON CONFLICT ("MigrationId") DO NOTHING;
                     """,
                    cancellationToken);
            }
        }
        catch
        {
            // История миграций не нужна для работы приложения — не прерываем запуск.
        }
    }

    private static async Task SeedAsync(
        AppDbContext db,
        Action<string>? log,
        CancellationToken cancellationToken)
    {
        var roles = await EnsureRolesAsync(db, cancellationToken);
        await EnsureUsersAsync(db, roles, cancellationToken);
        await EnsureReferenceDataAsync(db, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        log?.Invoke("Базовые роли, пользователи и справочники проверены/добавлены.");
    }

    private static async Task<Dictionary<string, Role>> EnsureRolesAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var existing = await db.Roles.ToListAsync(cancellationToken);

        var required = new (string Name, string Description, string Alias)[]
        {
            ("Methodologist", "Методист учебной части", "Методист"),
            ("Teacher", "Преподаватель", "Преподаватель"),
            ("Student", "Студент", "Студент"),
            ("Admin", "Администратор системы", "Администратор")
        };

        foreach (var (name, description, alias) in required)
        {
            var found = existing.FirstOrDefault(r => string.Equals(r.NameRole, name, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
            {
                // Заполняем псевдоним у ролей, созданных до появления столбца alias.
                if (string.IsNullOrWhiteSpace(found.Alias))
                    found.Alias = alias;
                continue;
            }

            var role = new Role { NameRole = name, Description = description, Alias = alias };
            db.Roles.Add(role);
            existing.Add(role);
        }

        await db.SaveChangesAsync(cancellationToken);
        return existing
            .GroupBy(r => r.NameRole, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    private static async Task EnsureUsersAsync(
        AppDbContext db,
        IReadOnlyDictionary<string, Role> roles,
        CancellationToken cancellationToken)
    {
        var existingLogins = await db.Users
            .Select(u => u.Login)
            .ToListAsync(cancellationToken);

        var seedUsers = new (string Login, string Password, string Role, string LastName, string FirstName, string Patronymic, string Email)[]
        {
            (AdminLogin, AdminPassword, "Admin", "Админов", "Администратор", "Системович", "admin@educore.local"),
            (MethodistLogin, MethodistPassword, "Methodologist", "Методистова", "Мария", "Ивановна", "methodist@educore.local"),
            (TeacherLogin, TeacherPassword, "Teacher", "Петров", "Пётр", "Петрович", "teacher@educore.local")
        };

        foreach (var seed in seedUsers)
        {
            if (existingLogins.Any(l => string.Equals(l, seed.Login, StringComparison.OrdinalIgnoreCase)))
                continue;

            if (!roles.TryGetValue(seed.Role, out var role))
                throw new InvalidOperationException($"Не найдена роль {seed.Role} при создании пользователя {seed.Login}.");

            db.Users.Add(new User
            {
                RoleId = role.Id,
                Login = seed.Login,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(seed.Password),
                LastName = seed.LastName,
                FirstName = seed.FirstName,
                Patronymic = seed.Patronymic,
                Email = seed.Email,
                CreatedAt = DateTime.UtcNow
            });
        }
    }

    private static async Task EnsureReferenceDataAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        // Курсы и типы кабинетов нельзя создать из интерфейса (только чтение),
        // поэтому без них администратор не сможет завести группу и кабинет.
        if (!await db.Courses.AnyAsync(cancellationToken))
        {
            db.Courses.AddRange(
                new Course { NameCourse = "1 курс" },
                new Course { NameCourse = "2 курс" },
                new Course { NameCourse = "3 курс" },
                new Course { NameCourse = "4 курс" });
        }

        if (!await db.TypeCabinets.AnyAsync(cancellationToken))
        {
            db.TypeCabinets.AddRange(
                new TypeCabinet { NameTypeCabinet = "Лекционная" },
                new TypeCabinet { NameTypeCabinet = "Лаборатория" },
                new TypeCabinet { NameTypeCabinet = "Компьютерный класс" });
        }

        if (!await db.Corpus.AnyAsync(cancellationToken))
            db.Corpus.Add(new Corpus { NameCorpus = "Главный корпус", Description = "Основной учебный корпус" });

        // M17: системная дисциплина «Разговоры о важном» вне учебного плана.
        var rvDiscipline = await db.Disciplines.FirstOrDefaultAsync(
            d => d.IsRv || d.NameDiscipline == "Разговоры о важном", cancellationToken);
        if (rvDiscipline is null)
        {
            db.Disciplines.Add(new Discipline
            {
                NameDiscipline = "Разговоры о важном",
                IsRv = true
            });
        }
        else if (!rvDiscipline.IsRv)
        {
            rvDiscipline.IsRv = true;
        }

        await db.SaveChangesAsync(cancellationToken);

        // Звонки: для каждого корпуса, у которого ещё нет ни одного звонка,
        // добавляем стандартную сетку из 8 пар (как в scripts/seed_bell_schedule.sql).
        var bells = new (string Number, TimeOnly Start, TimeOnly End)[]
        {
            ("1", new TimeOnly(9, 0), new TimeOnly(9, 45)),
            ("2", new TimeOnly(9, 50), new TimeOnly(10, 35)),
            ("3", new TimeOnly(10, 50), new TimeOnly(11, 35)),
            ("4", new TimeOnly(11, 55), new TimeOnly(12, 40)),
            ("5", new TimeOnly(13, 0), new TimeOnly(13, 45)),
            ("6", new TimeOnly(13, 50), new TimeOnly(14, 35)),
            ("7", new TimeOnly(14, 40), new TimeOnly(15, 25)),
            ("8", new TimeOnly(15, 30), new TimeOnly(16, 15))
        };

        var corpuses = await db.Corpus.ToListAsync(cancellationToken);
        var corpusIdsWithBells = await db.Lessons
            .Select(l => l.CorpusId)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var corpus in corpuses)
        {
            if (corpusIdsWithBells.Contains(corpus.Id))
                continue;

            foreach (var bell in bells)
            {
                db.Lessons.Add(new Lesson
                {
                    CorpusId = corpus.Id,
                    NumberLesson = bell.Number,
                    TimeStart = bell.Start,
                    TimeEnd = bell.End
                });
            }
        }
    }
}
