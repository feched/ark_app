# Разработка и запуск

## 1. Требования

| Инструмент | Версия |
|---|---|
| .NET SDK | 10.0+ (проверено на 10.0.403) |
| PostgreSQL | 16+ |
| Git | 2.40+ |
| IDE | Visual Studio 2022+ / JetBrains Rider / VS Code |

## 2. Клонирование и сборка

```bash
git clone https://github.com/feched/ark_app.git
cd ark_app
dotnet build
```

Solution: `ark_app.slnx`.

## 3. База данных

### 3.1. Создание БД

```sql
CREATE DATABASE ark_db;
```

### 3.2. Настройка подключения

Скопируйте шаблон:

```bash
cp API_ARK/appsettings.Development.example.json API_ARK/appsettings.Development.json
```

Укажите строку подключения и JWT-ключ:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=ark_db;Username=postgres;Password=YOUR_PASSWORD"
  },
  "Jwt": {
    "Key": "YOUR_LONG_RANDOM_SECRET_AT_LEAST_32_CHARS",
    "Issuer": "ARK_API",
    "Audience": "ARK_Client"
  }
}
```

`appsettings.Development.json` находится в `.gitignore`.

### 3.3. Миграции

```bash
dotnet ef database update \
  --project ARK_Infrastructure \
  --startup-project API_ARK
```

Если `dotnet ef` не установлен:

```bash
dotnet tool install --global dotnet-ef
```

### 3.4. Таблицы пользователей и ролей

Текущие миграции не создают `users` и `roles`. Примените скрипт:

```bash
psql -U postgres -d ark_db -f scripts/init_users_roles.sql
```

## 4. Запуск

### 4.1. API

```bash
dotnet run --project API_ARK
```

- HTTPS: <https://localhost:7015>
- HTTP: <http://localhost:5013>
- Swagger: <https://localhost:7015/swagger>

Если браузер не доверяет сертификату:

```bash
dotnet dev-certs https --trust
```

### 4.2. Клиент

```bash
dotnet run --project ark_app
```

Клиент обращается к `https://localhost:7015/`. Адрес задан в `ark_app/Services/ApiClient.cs`.

### 4.3. Тестовый пользователь

```bash
curl -k -X POST https://localhost:7015/api/auth/register-test \
  -H "Content-Type: application/json" \
  -d '{"login":"methodist","password":"Passw0rd!"}'
```

После этого можно войти в клиенте.

## 5. Структура решения

```text
API_ARK/
├── Controllers/        # Auth, Groups, Cabinets, Disciplines, Lookups
├── DTOs/               # Request/response-модели
├── Properties/         # launchSettings.json
├── Program.cs          # DI, JWT, Swagger
└── appsettings.json

ARK_Domain/
└── Entities/           # Role, User, Group, Cabinet, ...

ARK_Infrastructure/
├── Data/AppDbContext.cs
└── Migrations/

ark_app/
├── Models/             # DTO клиента
├── Services/           # ApiClient
├── ViewModels/         # MVVM
└── Views/              # Avalonia XAML
```

## 6. Соглашения

### Код

- C# 13, nullable enabled;
- один класс — один файл;
- имена сущностей — PascalCase, таблиц — snake_case;
- контроллеры тонкие; бизнес-логику выносить в сервисы;
- для новых сущностей добавлять DTO, а не принимать доменные модели напрямую.

### Git

- основная ветка — `main`;
- ветки: `feature/<кратко>`, `fix/<кратко>`;
- сообщения коммитов — в повелительном наклонении, осмысленные;
- Pull Request обязателен для существенных изменений.

Пример:

```text
feat: add schedule entity and group schedule endpoint
fix: create users and roles migration
docs: describe database schema
```

### Миграции

- одна миграция — одно логическое изменение;
- не редактировать применённые миграции;
- проверять `dotnet ef database update` на чистой БД.

## 7. Типовые проблемы

| Проблема | Решение |
|---|---|
| `dotnet ef` не найден | `dotnet tool install --global dotnet-ef` |
| Ошибка SSL-сертификата | `dotnet dev-certs https --trust` |
| `relation "users" does not exist` | Применить `scripts/init_users_roles.sql` |
| `401` на всех запросах | Проверить токен и заголовок `Authorization: Bearer` |
| Клиент не подключается | Проверить порт в `ApiClient.cs` и запущен ли API |
| Пароль БД не подходит | Проверить `appsettings.Development.json` |

## 8. Что ещё предстоит настроить

- автотесты (xUnit) и покрытие;
- CI на GitHub Actions: `dotnet build` и `dotnet test`;
- централизованное логирование;
- docker-compose для PostgreSQL;
- форматирование и анализаторы (`dotnet format`, `.editorconfig`).
