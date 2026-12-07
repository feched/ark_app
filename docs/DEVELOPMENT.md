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

### 3.4. Пользователи, роли и демо-данные

Миграция `AddUserSessions` создаёт `users`, `roles` и `user_session` на чистой базе. Для существующей базы можно применить идемпотентный скрипт:

```bash
psql -U postgres -d ark_db -f scripts/init_users_roles.sql
```

Демонстрационные роли и учётные записи для локальной разработки:

```bash
psql -U postgres -d ark_db -f scripts/seed_demo_users.sql
```

Скрипт сам создаёт недостающие роли, поэтому после миграций его достаточно для чистого запуска.

### 3.5. Звонки и демонстрационное расписание

Миграция `AddScheduleModule` создаёт `schedule_entry` и модель звонков `lessons`, `AddAdminArea` — нормализованный учебный план, `AddAdminRefinements` подключает legacy-таблицу `subgroup`, `AddScheduleSemester` добавляет семестр к урокам и индексы для контроля часов. Генератору M6 отдельная миграция не нужна: он использует существующие таблицы и сохраняет результат через `save-draft`. Для заполнения звонков по корпусам и демонстрационной недели:

```bash
psql -U postgres -d ark_db -f scripts/seed_bell_schedule.sql
psql -U postgres -d ark_db -f scripts/seed_schedule_demo.sql
```

`seed_bell_schedule.sql` добавляет по 8 звонков на корпус (без обеденных строк). `seed_schedule_demo.sql` создаёт преподавателей, аудитории, дисциплины и 175 пар для семи групп. Оба скрипта идемпотентны и предназначены только для локальной разработки.

| Логин | Роль | Пароль |
|---|---|---|
| `methodist` | `Methodologist` | `Passw0rd!` |
| `teacher` | `Teacher` | `Passw0rd!` |
| `student` | `Student` | `Passw0rd!` |
| `admin` | `Admin` | `Passw0rd!` |

> Скрипт предназначен только для разработки. Не используйте эти пароли на общих стендах и в продуктивной среде.

## 4. Запуск

### 4.1. API

```bash
dotnet run --project API_ARK --launch-profile https
```

- HTTPS: <https://localhost:7015>
- HTTP: <http://localhost:5013>
- Swagger: <https://localhost:7015/swagger>

Клиент по умолчанию использует `https://localhost:7015/`, поэтому запускайте профиль `https`. Профиль `http` слушает только `http://localhost:5013` и подойдёт для curl/Swagger без SSL.

Если браузер не доверяет сертификату:

```bash
dotnet dev-certs https --trust
```

### 4.2. Клиент

```bash
dotnet run --project ark_app
```

Клиент обращается к `https://localhost:7015/`. Адрес задан в `ark_app/Services/ApiClient.cs`.

### 4.3. Тестовые пользователи

После `scripts/seed_demo_users.sql` войдите в клиенте под одним из логинов: `methodist`, `teacher`, `student`, `admin` (пароль `Passw0rd!`). Клиент откроет экран, соответствующий роли. Под `teacher` сразу открывается кабинет преподавателя с личным расписанием, полученным по JWT. Под `admin` сразу открывается раздел «Администрирование» с вкладками «Пользователи», «Инфраструктура», «Учебный процесс», «Учебные планы» и «Расписание»; раздел «Обзор» удалён.

### 4.4. Тесты

```bash
dotnet test ARK_Tests/ARK_Tests.csproj
```

Тесты backend используют `WebApplicationFactory` и EF InMemory, поэтому PostgreSQL для них не нужен. Тесты клиента не создают окно Avalonia: проверяются ViewModel и файловое хранилище сессии. Административные тесты проверяют `403` для не-админов, дубликаты логинов, каскадное удаление, CRUD учебных планов, специализаций и подгрупп, а также создание урока расписания администратором. Тесты M5 проверяют расчёт часов в `CurriculumValidationService`, остаток по эндпоинту, фильтрацию дисциплин по плану, запрет перерасхода и разделение семестров. Тесты M6 проверяют генератор без БД (лимиты, занятость группы/преподавателя/аудитории, частичные неудачи), а также API генерации, отсутствие записи до сохранения, атомарное сохранение и отказ при конфликте или перерасходе. Тесты M7 проверяют личное расписание по JWT, запрет чужого `teacherId`, загрузку недели преподавателя, переключение дней, подсветку текущей пары и расчёт статистики по часам. Всего — 134 теста.

## 5. Структура решения

```text
API_ARK/
├── Controllers/        # Auth, Users, Groups, Subgroups, Cabinets, Disciplines, Specializations, Buildings, LessonTimes, Curricula, Lookups, Schedule
├── DTOs/               # Request/response-модели
├── Services/           # TokenService, DependencyHelper
├── Properties/         # launchSettings.json
├── Program.cs          # DI, JWT, Swagger
└── appsettings.json

ARK_Domain/
├── Entities/           # Role, User, Group, Subgroup, Cabinet, Lesson, ScheduleEntry, Curriculum, ...
└── Services/           # ScheduleConflictChecker, CurriculumValidationService, ScheduleGeneratorService

ARK_Infrastructure/
├── Data/AppDbContext.cs
└── Migrations/

ark_app/
├── Models/             # DTO клиента, StoredSession
├── Services/           # ApiClient, IApiClient, TokenStorage, AuthMessageHandler, NavigationService
├── ViewModels/         # MVVM: Login, Moderator, Admin, Users, Infrastructure, AcademicProcess, Curricula, ScheduleEditor, ...
└── Views/              # Avalonia XAML

ARK_Tests/
├── ApiFactory.cs                 # WebApplicationFactory + EF InMemory
├── ApiTestHelpers.cs             # вход, Bearer, общие проверки
├── AuthApiTests.cs               # login, refresh, logout, хэширование
├── RbacApiTests.cs               # 401/403 и доступ по ролям
├── AdminApiTests.cs              # пользователи, специализации, подгруппы, зависимости, каскад, учебные планы, урок админа
├── ScheduleTestData.cs           # звонки, группы и пары для тестов
├── ScheduleApiTests.cs           # чтение по семестрам, создание, изменение, 409, лимит часов
├── ScheduleGeneratorApiTests.cs  # генерация, сохранение черновика, отказы
├── TeacherScheduleApiTests.cs    # teacher/me по JWT, 401/403, полный ответ
├── CurriculumValidationServiceTests.cs # математика часов и остатка
├── ScheduleGeneratorServiceTests.cs    # слоты, занятость ресурсов, неудачи
├── ScheduleConflictCheckerTests.cs
├── StudentViewModelTests.cs
├── TeacherViewModelTests.cs      # неделя, дни, текущая пара, статистика
├── ScheduleEditorViewModelTests.cs
├── TokenServiceTests.cs
├── LoginViewModelTests.cs
└── TokenStorageTests.cs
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
| `relation "users" does not exist` | Применить миграции; при необходимости `scripts/init_users_roles.sql` |
| `401` сразу после входа | Проверить `Jwt:Key` и часы на машине |
| Клиент не восстанавливает сессию | Проверить `%LOCALAPPDATA%\EduCore\session.json` и срок refresh |
| `401` на всех запросах | Проверить токен и заголовок `Authorization: Bearer` |
| Клиент не подключается | Проверить порт в `ApiClient.cs` и запущен ли API |
| Пароль БД не подходит | Проверить `appsettings.Development.json` |

## 8. Что ещё предстоит настроить

- CI на GitHub Actions: `dotnet build` и `dotnet test`;
- централизованное логирование;
- docker-compose для PostgreSQL;
- форматирование и анализаторы (`dotnet format`, `.editorconfig`);
- ограничение попыток входа и журнал аудита.
