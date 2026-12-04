# API

## 1. Общие сведения

| Параметр | Значение |
|---|---|
| Базовый URL (dev, HTTPS) | `https://localhost:7015` |
| Базовый URL (dev, HTTP) | `http://localhost:5013` |
| Формат | JSON (`application/json`) |
| Авторизация | `Authorization: Bearer <access_token>` |
| Swagger (Development) | `https://localhost:7015/swagger` |
| Версия API | Пока без префикса; целевое соглашение — `/api/v1/...` |

Публично доступны только чтение групп и lookup-справочники — они нужны экрану общего расписания. Остальные справочники требуют JWT с ролью `Methodologist` или `Admin`.

## 2. Аутентификация

### POST `/api/auth/login`

Проверяет логин и пароль, создаёт серверную refresh-сессию и возвращает пару токенов.

**Запрос**

```json
{
  "login": "methodist",
  "password": "Passw0rd!",
  "rememberMe": true
}
```

**Ответ `200 OK`**

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIs...",
  "refreshToken": "F3x...",
  "role": "Methodologist",
  "accessTokenExpiresAt": "2026-12-04T10:15:00Z",
  "refreshTokenExpiresAt": "2027-01-03T10:00:00Z"
}
```

**Сроки жизни**

| Параметр | Значение |
|---|---|
| Access-токен | 15 минут (`Jwt:AccessTokenMinutes`) |
| Refresh при `rememberMe: true` | 30 дней (`Auth:RememberMeDays`) |
| Refresh при `rememberMe: false` | 8 часов (`Auth:SessionHours`) |

Access-токен содержит claims `nameid` и `role`. Refresh-токен существует только у клиента; в таблице `user_session` хранится его SHA-256 хэш.

**Ошибки**

| Код | Причина |
|---|---|
| `400 Bad Request` | Не передан логин или пароль |
| `401 Unauthorized` | Неверный логин или пароль |

### POST `/api/auth/refresh`

Обменивает действующий refresh-токен на новую пару токенов. Старая сессия отзывается (rotation), поэтому повторное использование старого refresh-токена возвращает `401`.

**Запрос**

```json
{
  "refreshToken": "F3x..."
}
```

**Ответ `200 OK`** — та же структура, что у `/login`, с новыми `accessToken` и `refreshToken`.

**Ошибки**

| Код | Причина |
|---|---|
| `400 Bad Request` | Refresh-токен не передан |
| `401 Unauthorized` | Сессия не найдена, отозвана или истекла |

### POST `/api/auth/logout`

Отзывает refresh-сессию. Повторный `/refresh` с этим токеном вернёт `401`.

**Запрос**

```json
{
  "refreshToken": "F3x..."
}
```

**Ответ `204 No Content`** — даже если токен уже был отозван.

## 3. Справочники и RBAC

| Метод | Endpoint | Доступ |
|---|---|---|
| GET | `/api/groups` | Анонимно |
| POST | `/api/groups` | `Methodologist`, `Admin` |
| GET/POST | `/api/cabinets` | `Methodologist`, `Admin` |
| GET/POST | `/api/disciplines` | `Methodologist`, `Admin` |
| GET | `/api/lookups/corpuses` | Анонимно |
| GET | `/api/lookups/courses` | Анонимно |
| GET | `/api/lookups/specializations` | Анонимно |

Недостаточная роль возвращает `403 Forbidden`, отсутствие или истечение access-токена — `401 Unauthorized`.

### 3.1. Группы

#### GET `/api/groups`

**Ответ `200 OK`**

```json
[
  {
    "id": 1,
    "numberGroup": "101",
    "courseName": "1 курс",
    "specializationName": "Информационные системы и программирование"
  }
]
```

#### POST `/api/groups`

**Запрос**

```json
{
  "numberGroup": "101",
  "corpusId": 1,
  "specializationId": 3,
  "courseId": 1
}
```

**Ответ `200 OK`**

```json
{
  "message": "Группа успешно создана",
  "id": 1
}
```

**Ошибка `400 Bad Request`** — ошибка валидации или БД.

### 3.2. Кабинеты

#### GET `/api/cabinets`

**Ответ `200 OK`**

```json
[
  {
    "id": 1,
    "numCab": "101",
    "corpusName": "Корпус 1",
    "typeName": "Лаборатория"
  }
]
```

#### POST `/api/cabinets`

**Запрос**

```json
{
  "numCab": "101"
}
```

**Ответ `200 OK`** — созданная сущность.

### 3.3. Дисциплины

#### GET `/api/disciplines`

**Ответ `200 OK`**

```json
[
  {
    "id": 1,
    "nameDiscipline": "Математика"
  }
]
```

#### POST `/api/disciplines`

**Запрос**

```json
{
  "nameDiscipline": "Математика"
}
```

**Ответ `200 OK`** — созданная сущность.

### 3.4. Lookup-данные

| Метод | Endpoint | Ответ |
|---|---|---|
| GET | `/api/lookups/corpuses` | `[{ "id": 1, "nameCorpus": "Корпус 1" }]` |
| GET | `/api/lookups/courses` | `[{ "id": 1, "nameCourse": "1 курс" }]` |
| GET | `/api/lookups/specializations` | `[{ "id": 1, "codeSpecialization": "09.02.07", "nameSpecialization": "..." }]` |

## 4. Планируемые endpoints

| Метод | Endpoint | Назначение |
|---|---|---|
| GET | `/api/schedule/group/{groupId}` | Расписание группы (уже вызывается клиентом) |
| GET | `/api/schedule/teacher/{userId}` | Расписание преподавателя |
| POST | `/api/schedule` | Создание пары |
| PUT | `/api/schedule/{id}` | Редактирование пары |
| DELETE | `/api/schedule/{id}` | Отмена пары |
| POST | `/api/schedule/versions` | Создание версии |
| POST | `/api/schedule/versions/{id}/publish` | Публикация версии |
| GET | `/api/schedule/conflicts` | Проверка конфликтов |
| POST | `/api/replacements` | Оформление замены |
| GET | `/api/reports/workload` | Отчёт по нагрузке |
| GET | `/api/reports/cabinets` | Отчёт по занятости аудиторий |
| GET | `/api/notifications` | Уведомления пользователя |

## 5. Коды ошибок

| Код | Значение |
|---|---|
| `200 OK` | Успех |
| `204 No Content` | Успех без тела (logout) |
| `400 Bad Request` | Некорректные данные |
| `401 Unauthorized` | Нет, неверный или просроченный токен |
| `403 Forbidden` | Недостаточно прав (роль не подходит) |
| `404 Not Found` | Объект не найден |
| `500 Internal Server Error` | Внутренняя ошибка |

## 6. Пример запроса

```bash
# 1. Вход
LOGIN_RESPONSE=$(curl -k -s -X POST https://localhost:7015/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"login":"methodist","password":"Passw0rd!","rememberMe":true}')

ACCESS_TOKEN=$(echo "$LOGIN_RESPONSE" | python -c "import sys,json; print(json.load(sys.stdin)['accessToken'])")
REFRESH_TOKEN=$(echo "$LOGIN_RESPONSE" | python -c "import sys,json; print(json.load(sys.stdin)['refreshToken'])")

# 2. Запрос с access-токеном
curl -k https://localhost:7015/api/groups \
  -H "Authorization: Bearer $ACCESS_TOKEN"

# 3. Обновление пары токенов (старый refresh становится недействительным)
curl -k -X POST https://localhost:7015/api/auth/refresh \
  -H "Content-Type: application/json" \
  -d "{\"refreshToken\":\"$REFRESH_TOKEN\"}"
```
