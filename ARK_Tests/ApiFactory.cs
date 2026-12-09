using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ARK_Tests;

/// <summary>
/// Поднимает API в памяти и заменяет PostgreSQL на EF InMemory.
/// Каждый экземпляр получает отдельную базу, поэтому тесты изолированы.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string TestPassword = "Passw0rd!";

    private readonly string _databaseName = $"ark-tests-{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "integration-test-signing-key-that-is-long-enough-123456",
                ["Jwt:Issuer"] = "ARK_API",
                ["Jwt:Audience"] = "ARK_Client",
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Auth:RememberMeDays"] = "30",
                ["Auth:SessionHours"] = "8"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();

            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
        });
    }

    public async Task SeedAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var methodologist = new Role { NameRole = "Methodologist", Description = "Методист" };
        var teacher = new Role { NameRole = "Teacher", Description = "Преподаватель" };
        var student = new Role { NameRole = "Student", Description = "Студент" };
        var admin = new Role { NameRole = "Admin", Description = "Администратор" };

        db.Roles.AddRange(methodologist, teacher, student, admin);

        db.Users.AddRange(
            NewUser(methodologist, "methodist"),
            NewUser(teacher, "teacher"),
            NewUser(student, "student"),
            NewUser(admin, "admin"));

        // Минимальный набор справочников для административных тестов.
        var corpus = new Corpus { NameCorpus = "Главный корпус" };
        var course = new Course { NameCourse = "1 курс" };
        var specialization = new Specialization
        {
            CodeSpecialization = "09.02.07",
            NameSpecialization = "Информационные системы и программирование",
            ShortName = "РУПО"
        };
        var discipline = new Discipline { NameDiscipline = "Математика" };
        var cabinetType = new TypeCabinet { NameTypeCabinet = "Лекционная" };

        db.AddRange(
            corpus,
            course,
            specialization,
            discipline,
            cabinetType,
            new Cabinet
            {
                NumCab = "101",
                Corpus = corpus,
                TypeCabinet = cabinetType
            });

        await db.SaveChangesAsync();

        static User NewUser(Role role, string login) => new()
        {
            Role = role,
            Login = login,
            FirstName = login,
            LastName = "Тестов",
            Email = $"{login}@example.local",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(TestPassword),
            CreatedAt = DateTime.UtcNow
        };
    }
}
