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

## 2. Аутентификация

### POST `/api/auth/login`

Возвращает JWT для дальнейших запросов.

**Запрос**

```json
{
  "login": "methodist",
  "password": "Passw0rd!"
}
```

**Ответ `200 OK`**

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIs...",
  "role": "Methodologist"
}
```

**Ошибки**

| Код | Причина |
|---|---|
| `401 Unauthorized` | Неверный логин или пароль |

Токен содержит claims `nameid` и `role`, срок действия — 8 часов.

### POST `/api/auth/register-test`

> **Только для разработки.** Создаёт пользователя с ролью `Methodologist`. Перед продуктивом endpoint необходимо отключить или защитить.

**Запрос**

```json
{
  "login": "methodist",
  "password": "Passw0rd!"
}
```

**Ответ `200 OK`** — текст `Пользователь успешно создан`.

**Ошибка `400 Bad Request`** — пользователь уже существует.

## 3. Справочники

Все endpoints ниже требуют авторизации (`[Authorize]`).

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
| `400 Bad Request` | Некорректные данные |
| `401 Unauthorized` | Нет или неверный токен |
| `403 Forbidden` | Недостаточно прав |
| `404 Not Found` | Объект не найден |
| `500 Internal Server Error` | Внутренняя ошибка |

## 6. Пример запроса

```bash
TOKEN=$(curl -k -s -X POST https://localhost:7015/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"login":"methodist","password":"Passw0rd!"}' \
  | python -c "import sys,json; print(json.load(sys.stdin)['accessToken'])")

curl -k https://localhost:7015/api/groups \
  -H "Authorization: Bearer $TOKEN"
```
