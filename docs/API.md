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
| GET | `/api/schedule/group/{id}` | Анонимно |
| GET | `/api/schedule/teacher/{id}` | Анонимно |
| GET | `/api/schedule/corpus/{id}` | Анонимно |
| POST | `/api/schedule` | `Methodologist`, `Admin` |
| PUT | `/api/schedule/{id}` | `Methodologist`, `Admin` |

Недостаточная роль возвращает `403 Forbidden`, отсутствие или истечение access-токена — `401 Unauthorized`.

### 3.1. Группы

#### GET `/api/groups`

**Ответ `200 OK`**

```json
[
  {
    "id": 1,
    "numberGroup": "101",
    "corpusId": 1,
    "courseId": 1,
    "courseName": "1 курс",
    "specializationName": "Информационные системы и программирование"
  }
]
```

Необязательный query-параметр `corpusId` ограничивает список группами одного корпуса:
`GET /api/groups?corpusId=1`.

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
| GET | `/api/lookups/lessons?corpusId=1` | `[{ "id": 1, "number": "1", "timeStart": "09:00", "timeEnd": "09:45" }]` |
| GET | `/api/lookups/teachers` | `[{ "id": 8, "fullName": "Е. А. Иванова" }]` |
| GET | `/api/lookups/cabinets?corpusId=1` | `[{ "id": 3, "numCab": "101", "corpusId": 1, "corpusName": "...", "typeName": "..." }]` |

## 4. Расписание

Модуль M2 хранит недельную сетку в таблице `schedule_entry`: день недели по ISO (1 — понедельник, 6 — суббота), звонок, группа, преподаватель, аудитория и дисциплина. Звонки берутся из таблицы `lessons` и привязаны к корпусу группы.

Чтение расписания публичное: экран общего расписания доступен без входа. Создание и изменение уроков требуют роли `Methodologist` или `Admin`.

Необязательный query-параметр `date` (`YYYY-MM-DD`) задаёт любую дату нужной недели. Если он не передан, используется текущая дата. Неделя всегда начинается с понедельника и содержит дни с понедельника по субботу.

### 4.1. Расписание группы

#### GET `/api/schedule/group/{groupId}?date=2026-12-02`

**Ответ `200 OK`** (фрагмент: показан один день из шести)

```json
{
  "groupId": 1,
  "groupNumber": "101",
  "corpusId": 1,
  "weekStart": "2026-11-30",
  "lessons": [
    { "id": 1, "number": 1, "timeStart": "09:00", "timeEnd": "09:45" },
    { "id": 2, "number": 2, "timeStart": "09:50", "timeEnd": "10:35" }
  ],
  "days": [
    {
      "dayOfWeek": 3,
      "date": "2026-12-02",
      "entries": [
        {
          "id": 10,
          "dayOfWeek": 3,
          "lessonId": 1,
          "lessonNumber": 1,
          "timeStart": "09:00",
          "timeEnd": "09:45",
          "disciplineId": 4,
          "discipline": "Математика",
          "teacherId": 8,
          "teacher": "Е. А. Иванова",
          "cabinetId": 3,
          "cabinet": "101",
          "groupId": 1,
          "groupNumber": "101",
          "corpusName": "Отделение Метрополитена",
          "isReplacement": false
        }
      ]
    }
  ]
}
```

`days` всегда содержит шесть элементов (Пн–Сб), даже если занятий нет.

**Ошибки**

| Код | Причина |
|---|---|
| `404 Not Found` | Группа не найдена |

### 4.2. Расписание преподавателя

#### GET `/api/schedule/teacher/{teacherId}?date=2026-12-02`

Возвращает ту же структуру дней и уроков, что и расписание группы, но выборка идёт по `teacherId`. В `lessons` попадают только звонки, которые реально встречаются в расписании преподавателя.

```json
{
  "teacherId": 8,
  "teacherName": "Е. А. Иванова",
  "weekStart": "2026-11-30",
  "lessons": [],
  "days": []
}
```

### 4.3. Расписание корпуса на день

#### GET `/api/schedule/corpus/{corpusId}?date=2026-12-02`

Используется дневной сеткой «группы × уроки» на экране общего расписания.

```json
{
  "corpusId": 1,
  "corpusName": "Отделение Метрополитена",
  "date": "2026-12-02",
  "dayOfWeek": 3,
  "lessons": [],
  "groups": [
    {
      "groupId": 1,
      "numberGroup": "101",
      "courseName": "1 курс",
      "entries": []
    }
  ]
}
```

`groups` содержит все группы корпуса, включая группы без занятий в этот день.

### 4.4. Создание урока

#### POST `/api/schedule`

Требуется роль `Methodologist` или `Admin`.

**Запрос**

```json
{
  "dayOfWeek": 3,
  "lessonId": 1,
  "groupId": 1,
  "teacherId": 8,
  "cabinetId": 3,
  "disciplineId": 4
}
```

**Ответ `201 Created`**

```json
{ "id": 10 }
```

**Проверки**

- `dayOfWeek` — от 1 до 7;
- звонок, группа, преподаватель, аудитория и дисциплина должны существовать;
- звонок должен относиться к корпусу группы;
- аудитория либо не имеет корпуса (данные, созданные до M2), либо относится к корпусу группы;
- в одном слоте не должно быть двух уроков у одной группы, одного преподавателя или одной аудитории.

**Ошибки**

| Код | Причина |
|---|---|
| `400 Bad Request` | Некорректные данные или звонок/аудитория другого корпуса |
| `403 Forbidden` | Недостаточно прав |
| `409 Conflict` | Накладка группы, преподавателя или аудитории |

**Ответ `409 Conflict`**

```json
{
  "message": "Конфликт расписания",
  "conflicts": [
    {
      "type": "teacher",
      "entryId": 10,
      "message": "Преподаватель Е. А. Иванова уже занят в это время"
    }
  ]
}
```

`type` принимает значения `group`, `teacher`, `cabinet`. Клиент показывает массив `conflicts` пользователю.

### 4.5. Изменение урока

#### PUT `/api/schedule/{id}`

Тело запроса и правила те же, что у `POST`. Текущий урок исключается из проверки конфликтов, поэтому повторное сохранение без изменений не считается накладкой.

**Ответ `200 OK`**

```json
{ "id": 10 }
```

**Ошибки**

| Код | Причина |
|---|---|
| `400 Bad Request` | Некорректные данные |
| `403 Forbidden` | Недостаточно прав |
| `404 Not Found` | Урок не найден |
| `409 Conflict` | Накладка группы, преподавателя или аудитории |

## 5. Планируемые endpoints

| Метод | Endpoint | Назначение |
|---|---|---|
| DELETE | `/api/schedule/{id}` | Отмена пары |
| GET | `/api/schedule/conflicts` | Массовая проверка конфликтов |
| POST | `/api/schedule/versions` | Создание версии |
| POST | `/api/schedule/versions/{id}/publish` | Публикация версии |
| POST | `/api/replacements` | Оформление замены |
| GET | `/api/reports/workload` | Отчёт по нагрузке |
| GET | `/api/reports/cabinets` | Отчёт по занятости аудиторий |
| GET | `/api/notifications` | Уведомления пользователя |

## 6. Коды ошибок

| Код | Значение |
|---|---|
| `200 OK` | Успех |
| `201 Created` | Объект создан (новый урок) |
| `204 No Content` | Успех без тела (logout) |
| `400 Bad Request` | Некорректные данные |
| `401 Unauthorized` | Нет, неверный или просроченный токен |
| `403 Forbidden` | Недостаточно прав (роль не подходит) |
| `404 Not Found` | Объект не найден |
| `409 Conflict` | Накладка расписания (группа, преподаватель или аудитория) |
| `500 Internal Server Error` | Внутренняя ошибка |

## 7. Пример запроса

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

# 4. Публичное расписание группы и создание урока
curl -k "https://localhost:7015/api/schedule/group/1?date=2026-12-02"

curl -k -X POST https://localhost:7015/api/schedule \
  -H "Authorization: Bearer $ACCESS_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"dayOfWeek":3,"lessonId":1,"groupId":1,"teacherId":8,"cabinetId":3,"disciplineId":4}'
```
