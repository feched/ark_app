using System.Text;
using API_ARK.Services;
using ARK_Infrastructure.Data;
using ARK_Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

namespace API_ARK;

/// <summary>
/// Сборка ASP.NET Core-хоста API. Используется и обычной точкой входа
/// API_ARK, и встроенным лаунчером EduCore (single-file exe).
/// </summary>
public static class ArkApiHost
{
    private const string ConnectionStringEnvironmentVariable = "ConnectionStrings__DefaultConnection";
    private const string JwtKeyEnvironmentVariable = "Jwt__Key";

    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configureBuilder = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configureBuilder?.Invoke(builder);

        // Секреты не хранятся в appsettings.Development.json: строка подключения
        // и ключ JWT задаются переменными окружения или менеджером секретов.
        ValidateSecrets(builder.Configuration, builder.Environment);

        // 1. Подключение к БД
        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

        // 2. Настройка JWT
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = builder.Configuration["Jwt:Issuer"],
                    ValidAudience = builder.Configuration["Jwt:Audience"],
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
            });

        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<TokenService>();
        builder.Services.AddSingleton<CurriculumExcelParser>();
        builder.Services.AddHostedService<GroupProgressionHostedService>();

        // AddApplicationPart гарантирует, что контроллеры API_ARK найдутся
        // и при запуске из другого exe-лаунчера (single-file сборка).
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ArkApiHost).Assembly);
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "ARK API", Version = "v1" });

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Description = "Введите JWT токен вот так: Bearer {ваш_токен}",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });

            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
            });
        });

        var app = builder.Build();

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
            app.UseHttpsRedirection();
        }

        app.UseAuthentication(); // Важно: строго перед Authorization
        app.UseAuthorization();
        app.MapControllers();

        return app;
    }

    /// <summary>
    /// Проверяет обязательные секреты и выдаёт понятное сообщение вместо
    /// невнятного падения Npgsql/JWT, если переменные окружения не заданы.
    /// </summary>
    private static void ValidateSecrets(IConfiguration configuration, IHostEnvironment environment)
    {
        // Интеграционные тесты (ApiFactory) используют собственную конфигурацию
        // и EF InMemory, поэтому проверка секретов для среды Testing отключена.
        if (environment.IsEnvironment("Testing"))
            return;

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString) ||
            connectionString.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Не задана строка подключения к PostgreSQL. " +
                $"Укажите её в переменной окружения {ConnectionStringEnvironmentVariable} " +
                "(например, Host=localhost;Port=5432;Database=ark_db;Username=postgres;Password=ваш_пароль). " +
                "Подробности — в docs/DEVELOPMENT.md.");
        }

        var jwtKey = configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) ||
            jwtKey.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase) ||
            Encoding.UTF8.GetByteCount(jwtKey) < 32)
        {
            throw new InvalidOperationException(
                "Не задан ключ подписи JWT (Jwt:Key). " +
                $"Задайте случайный секрет длиной не менее 32 байт в переменной окружения {JwtKeyEnvironmentVariable}. " +
                "Подробности — в docs/DEVELOPMENT.md.");
        }
    }
}
