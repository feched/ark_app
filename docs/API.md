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

Публично доступны чтение групп, список корпусов и lookup-справочники — они нужны экрану общего расписания. Чтение кабинетов и дисциплин требует JWT с ролью `Methodologist` или `Admin`. Все изменения справочных данных, управление пользователями и учебные планы доступны только роли `Admin`.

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
| POST/PUT/DELETE | `/api/groups` | `Admin` |
| GET | `/api/buildings`, `/api/buildings/{id}` | Анонимно |
| POST/PUT/DELETE | `/api/buildings` | `Admin` |
| GET | `/api/cabinets`, `/api/disciplines` | `Methodologist`, `Admin` |
| POST/PUT/DELETE | `/api/cabinets`, `/api/disciplines` | `Admin` |
| GET | `/api/lessontimes` | `Methodologist`, `Admin` |
| POST/PUT/DELETE | `/api/lessontimes` | `Admin` |
| GET | `/api/users`, `/api/users/roles` | `Admin` |
| POST/PUT/DELETE | `/api/users` | `Admin` |
| GET/POST/PUT/DELETE | `/api/curricula` | `Admin` |
| POST | `/api/curricula/import`, `/api/curricula/import/confirm` | `Admin` |
| GET | `/api/{entity}/{id}/dependencies` | `Admin` |
| GET | `/api/lookups/corpuses` | Анонимно |
| GET | `/api/lookups/courses` | Анонимно |
| GET | `/api/lookups/specializations` | Анонимно |
| GET | `/api/schedule/group/{id}` | Анонимно |
| GET | `/api/schedule/teacher/me` | `Teacher` |
| GET | `/api/schedule/teacher/{id}` | `Methodologist`, `Admin` |
| GET | `/api/schedule/corpus/{id}` | Анонимно |
| GET | `/api/schedule/remaining-hours` | `Methodologist`, `Admin` |
| GET | `/api/schedule/curriculum` | `Methodologist`, `Admin` |
| POST | `/api/schedule/generate-draft` | `Methodologist`, `Admin` |
| POST | `/api/schedule/save-draft` | `Methodologist`, `Admin` |
| POST | `/api/schedule` | `Methodologist`, `Admin` |
| PUT | `/api/schedule/{id}` | `Methodologist`, `Admin` |
| GET | `/api/notes/recipients` | `Teacher` |
| POST | `/api/notes` | `Teacher` |
| GET | `/api/notes/sent` | `Teacher` |
| GET | `/api/notes/inbox`, `/api/notes/unread-count` | `Methodologist`, `Admin` |
| POST | `/api/notes/{id}/read` | `Methodologist`, `Admin` |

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
    "corpusName": "Корпус 1",
    "courseId": 1,
    "courseName": "1 курс",
    "specializationId": 3,
    "specializationName": "Информационные системы и программирование",
    "yearAdmission": "2026-09-01T00:00:00Z"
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
  "courseId": 1,
  "yearAdmission": "2026-09-01T00:00:00Z"
}
```

`yearAdmission` необязателен: если не передан, используется текущая дата.

**Ответ `200 OK`**

```json
{
  "message": "Группа успешно создана",
  "id": 1
}
```

**Ошибка `400 Bad Request`** — ошибка валидации: пустой номер, несуществующий корпус/курс/специальность или дубликат номера группы. Номер сравнивается без учёта регистра и внешних пробелов, поэтому «105» и « 105 » — одна и та же группа.

#### PUT `/api/groups/{id}`

Тело запроса совпадает с `POST`. Ответ `200 OK` — `{ "id": 1 }`.

#### DELETE `/api/groups/{id}?cascade=true`

Удаляет группу. Если у группы есть уроки в расписании, без `cascade=true` возвращается `409` с информацией о зависимостях; с `cascade=true` уроки удаляются вместе с группой. Ответ `204 No Content`.

### 3.2. Кабинеты

#### GET `/api/cabinets`

**Ответ `200 OK`**

```json
[
  {
    "id": 1,
    "numCab": "101",
    "corpusId": 1,
    "corpusName": "Корпус 1",
    "typeCabinetId": 2,
    "typeName": "Лаборатория"
  }
]
```

Необязательный query-параметр `corpusId` ограничивает список кабинетами одного корпуса.

#### POST `/api/cabinets`

**Запрос**

```json
{
  "numCab": "101",
  "corpusId": 1,
  "typeCabinetId": 2
}
```

**Ответ `200 OK`** — созданная сущность. `corpusId` и `typeCabinetId` могут быть `null` или `0`. Номер сравнивается без учёта регистра и внешних пробелов в пределах корпуса.

#### PUT `/api/cabinets/{id}`

Тело запроса совпадает с `POST`. Ответ `200 OK` — обновлённая сущность.

#### DELETE `/api/cabinets/{id}?cascade=true`

Удаляет кабинет. Без `cascade=true` при наличии уроков в расписании возвращается `409`; с каскадом уроки удаляются. Ответ `204 No Content`.

### 3.3. Дисциплины

#### GET `/api/disciplines?search=мдк0202`

**Ответ `200 OK`**

```json
[
  {
    "id": 1,
    "nameDiscipline": "Разработка программных модулей",
    "code": "МДК.02.02",
    "isSplitIntoSubgroups": true,
    "curriculumCount": 1
  }
]
```

Параметр `search` необязателен. Запрос нормализуется: точки, дефисы и пробелы удаляются, регистр игнорируется, поэтому `мдк 02 02`, `МДК.02.02` и `мдк0202` находят одну и ту же дисциплину. Поиск выполняется по названию и по индексу `code` из учебного плана.

`code` — первый непустой индекс дисциплины во всех строках учебных планов; `isSubgrouped` — признак того, что хотя бы одна строка плана делит дисциплину на подгруппы.

#### POST `/api/disciplines`

**Запрос**

```json
{
  "nameDiscipline": "Математика"
}
```

**Ответ `200 OK`** — созданная сущность.

#### PUT `/api/disciplines/{id}`

Тело запроса совпадает с `POST`. Название должно быть уникальным. Ответ `200 OK` — обновлённая сущность.

Название сравнивается без учёта регистра и внешних пробелов: «Русский язык» и «  русский язык  » считаются одной дисциплиной, повторное создание возвращает `400`.

#### DELETE `/api/disciplines/{id}?cascade=true`

Удаляет дисциплину. Если она используется в расписании или учебных планах, без `cascade=true` возвращается `409`; с каскадом связанные уроки, строки планов и семестровые нагрузки удаляются. Ответ `204 No Content`.

### 3.4. Корпуса

#### GET `/api/buildings`

Публичный список корпусов с количеством связанных групп, кабинетов и звонков.

#### GET `/api/buildings/{id}`

Публичные данные одного корпуса.

#### POST `/api/buildings`

Требуется роль `Admin`.

```json
{
  "nameCorpus": "Корпус 1",
  "description": "Главный корпус"
}
```

**Ответ `201 Created`** — созданный корпус.

#### PUT `/api/buildings/{id}`

Тело запроса совпадает с `POST`; ответ `200 OK`.

#### DELETE `/api/buildings/{id}?cascade=true`

Удаляет корпус. Без `cascade=true` при наличии групп, кабинетов, звонков или уроков расписания возвращается `409`; с каскадом все связанные записи удаляются. Ответ `204 No Content`.

### 3.5. Lookup-данные

| Метод | Endpoint | Ответ |
|---|---|---|
| GET | `/api/lookups/corpuses` | `[{ "id": 1, "nameCorpus": "Корпус 1" }]` |
| GET | `/api/lookups/courses` | `[{ "id": 1, "nameCourse": "1 курс" }]` |
| GET | `/api/lookups/specializations` | `[{ "id": 1, "codeSpecialization": "09.02.07", "nameSpecialization": "..." }]` |
| GET | `/api/lookups/lessons?corpusId=1` | `[{ "id": 1, "number": "1", "timeStart": "09:00", "timeEnd": "09:45" }]` |
| GET | `/api/lookups/teachers` | `[{ "id": 8, "fullName": "Е. А. Иванова" }]` |
| GET | `/api/lookups/cabinets?corpusId=1` | `[{ "id": 3, "numCab": "101", "corpusId": 1, "corpusName": "...", "typeName": "..." }]` |

`GET /api/lookups/teachers` принимает необязательные `disciplineId`, `groupId`, `subgroupId` и `lessonType`. С `disciplineId` возвращаются преподаватели, закреплённые за дисциплиной в нагрузке, и преподаватели без нагрузки; с `groupId` — преподаватели с допуском к специальности группы и преподаватели без допусков. Явное закрепление дисциплины в нагрузке важнее допуска по специальности: такой преподаватель остаётся в списке и для групп другой специальности.

С M14 при передаче `subgroupId` или `lessonType` (`Theory`/`Practice`) возвращаются только преподаватели, явно закреплённые в нагрузке за этим видом занятия и областью: для теории — строка `Theory` всей группы, для практики подгруппы — строка `Practice` с этим `subgroupId`. Если подходящих закреплений нет, возвращается пустой массив `[]`; редактор расписания в этом случае показывает сообщение «Преподаватель не закреплён в нагрузке…» вместо пустого списка выбора.

### 3.6. Проверка зависимостей и удаление

Все удаляемые сущности административного раздела поддерживают единый контракт.

#### GET `/api/{entity}/{id}/dependencies`

Доступно только `Admin`. Параметр `entity`: `users`, `buildings`, `lessontimes`, `groups`, `cabinets`, `disciplines`, `curricula`.

**Ответ `200 OK`**

```json
{
  "count": 3,
  "details": "уроков в расписании: 2, строк учебных планов: 1"
}
```

Если зависимостей нет, `count` равен `0`, а `details` — пустая строка.

#### DELETE `/api/{entity}/{id}?cascade=true`

Без `cascade=true` при `count > 0` возвращается `409 Conflict` с тем же телом. Клиент показывает подтверждение, после чего повторяет запрос с `cascade=true`. При успехе — `204 No Content`.

## 4. Расписание

Модуль M2 хранит недельную сетку в таблице `schedule_entry`: день недели по ISO (1 — понедельник, 6 — суббота), звонок, группа, преподаватель, аудитория, дисциплина и семестр. Звонки берутся из таблицы `lessons` и привязаны к корпусу группы. Начиная с M5 урок проверяется по часам учебного плана: один урок считается за два академических часа.

Расписание группы и корпуса доступно без входа. Личное расписание преподавателя (`teacher/me`) защищено ролью `Teacher` и берёт идентификатор из JWT, а выборка по произвольному `teacherId` доступна только `Methodologist` и `Admin`. Создание и изменение уроков требуют роли `Methodologist` или `Admin`.

Необязательный query-параметр `date` (`YYYY-MM-DD`) задаёт любую дату нужной недели. Если он не передан, используется текущая дата. Неделя всегда начинается с понедельника и содержит дни с понедельника по субботу.

Необязательный query-параметр `semester` (1–12) фильтрует уроки по семестру. Личное расписание преподавателя передаёт его из своего селектора, а публичные экраны и редактор расписания методиста/администратора работают без него — тогда возвращаются уроки всех семестров. В редакторе методиста/администратора семестр не выбирается: для нового урока он определяется по курсу группы (`1 курс` — 1 семестр, `2 курс` — 3 семестр и т. д.), а при редактировании сохраняется семестр существующего урока.

### 4.1. Расписание группы

#### GET `/api/schedule/group/{groupId}?date=2026-12-02&semester=1`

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
          "subgroupId": null,
          "subgroupNumber": "",
          "corpusName": "Отделение Метрополитена",
          "semesterNumber": 1,
          "isReplacement": false
        },
        {
          "id": 11,
          "dayOfWeek": 3,
          "lessonId": 1,
          "lessonNumber": 1,
          "disciplineId": 7,
          "discipline": "Информатика",
          "teacherId": 9,
          "teacher": "А. В. Петров",
          "cabinetId": 4,
          "cabinet": "102",
          "groupId": 1,
          "groupNumber": "101",
          "subgroupId": 2,
          "subgroupNumber": "2",
          "corpusName": "Отделение Метрополитена",
          "semesterNumber": 1,
          "isReplacement": false
        }
      ]
    }
  ]
}
```

`days` всегда содержит шесть элементов (Пн–Сб), даже если занятий нет. В одном слоте может быть несколько записей: параллельные уроки подгрупп отличаются `subgroupId` и `subgroupNumber`.

**Ошибки**

| Код | Причина |
|---|---|
| `404 Not Found` | Группа не найдена |

### 4.2. Личное расписание преподавателя

#### GET `/api/schedule/teacher/me?date=2026-12-02&semester=1`

Требуется роль `Teacher`. Идентификатор пользователя берётся из claim `nameid` access-токена, поэтому передать чужой `teacherId` через URL нельзя. Возвращает ту же структуру дней и уроков, что и расписание группы, плюс ФИО и список дисциплин преподавателя в выбранном семестре.

```json
{
  "teacherId": 25,
  "teacherName": "А. В. Ситало",
  "teacherFullName": "Алексей Валерьевич Ситало",
  "disciplines": ["Информатика", "Математика"],
  "semesterNumber": 1,
  "weekStart": "2026-12-07",
  "lessons": [
    { "id": 1, "number": 1, "timeStart": "09:00", "timeEnd": "10:30" }
  ],
  "days": [
    {
      "dayOfWeek": 2,
      "date": "2026-12-08",
      "entries": [
        {
          "id": 177,
          "dayOfWeek": 2,
          "lessonId": 1,
          "lessonNumber": 1,
          "timeStart": "09:00",
          "timeEnd": "10:30",
          "disciplineId": 1,
          "discipline": "Математика",
          "teacherId": 25,
          "teacher": "А. В. Ситало",
          "cabinetId": 3,
          "cabinet": "214",
          "groupId": 1,
          "groupNumber": "102",
          "corpusName": "Корпус 1",
          "semesterNumber": 1,
          "isReplacement": false
        }
      ]
    }
  ]
}
```

**Ошибки**

| Код | Причина |
|---|---|
| `401 Unauthorized` | Нет или истёк access-токен |
| `403 Forbidden` | Роль не `Teacher` |
| `404 Not Found` | Пользователь из токена не найден |

#### GET `/api/schedule/teacher/{teacherId}?date=2026-12-02&semester=1`

Служебная выборка по явному идентификатору для `Methodologist` и `Admin`. Структура ответа совпадает с `teacher/me`. Обычный преподаватель получает `403` и должен пользоваться личным маршрутом.

### 4.2.1. Дисциплины преподавателя

#### GET `/api/teacher/{id}/disciplines`

Доступно ролям `Teacher`, `Methodologist`, `Admin`. Преподаватель может запросить только собственный `id`; для чужого возвращается `403`. Список объединяет фактически проведённые уроки и закреплённую нагрузку, а также содержит закреплённые группы, итоговые часы и признак подгрупп:

```json
{
  "teacherId": 25,
  "teacherName": "Ситало Алексей Валерьевич",
  "disciplines": [
    {
      "disciplineId": 1,
      "discipline": "Математика",
      "groups": ["102", "207"],
      "totalHours": 60,
      "isSubgrouped": true,
      "hasHours": true,
      "hoursLabel": "60 ч. · по подгруппам",
      "subgroupMarker": "по подгруппам"
    }
  ]
}
```

`totalHours` рассчитывается по строке учебного плана: если `isSubgrouped = true`, лабораторные/практические часы (`labs`) удваиваются. Для дисциплин, встречающихся только в расписании без закрепления, `totalHours` равен `null` (`hasHours = false`). Используется вкладкой «Мои дисциплины» в кабинете преподавателя.

### 4.3. Расписание корпуса на день

#### GET `/api/schedule/corpus/{corpusId}?date=2026-12-02`

Используется дневной сеткой «группы × уроки» на экране общего расписания. Редактор расписания методиста/администратора запрашивает этот маршрут без `semester` и показывает уроки всех семестров.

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

### 4.4. Остаток часов по дисциплине

#### GET `/api/schedule/remaining-hours?groupId=1&disciplineId=4&semester=1`

Требуется роль `Methodologist` или `Admin`. Возвращает часы учебного плана и уже занятые часы для выбранной группы, дисциплины и семестра.

```json
{
  "groupId": 1,
  "disciplineId": 4,
  "semesterNumber": 1,
  "hasPlan": true,
  "planned": 108,
  "scheduled": 54,
  "remaining": 54,
  "lessonsScheduled": 27,
  "lessonsRemaining": 27,
  "hoursPerLesson": 2
}
```

- `planned` — часы дисциплины в семестре по учебному плану;
- `scheduled` — часы, уже занятые уроками расписания;
- `remaining` — остаток (может быть отрицательным при перерасходе);
- `lessonsRemaining` — остаток в уроках при коэффициенте `hoursPerLesson`;
- `hasPlan = false`, если дисциплина не найдена в плане группы.

**Ошибки**

| Код | Причина |
|---|---|
| `400 Bad Request` | Некорректный номер семестра |
| `403 Forbidden` | Недостаточно прав |
| `404 Not Found` | Группа или дисциплина не найдена |

### 4.5. Дисциплины учебного плана группы

#### GET `/api/schedule/curriculum?groupId=1&semester=1`

Требуется роль `Methodologist` или `Admin`. Возвращает дисциплины плана, у которых есть часы в выбранном семестре. Редактор расписания использует список, чтобы подобрать дисциплину по умолчанию для семестра, вычисленного по курсу группы.

```json
{
  "hasPlan": true,
  "curriculumId": 3,
  "curriculumName": "План 2026",
  "semesterNumber": 1,
  "hoursPerLesson": 2,
  "disciplines": [
    {
      "disciplineId": 4,
      "disciplineName": "Математика",
      "planned": 108,
      "scheduled": 54,
      "remaining": 54,
      "lessonsScheduled": 27,
      "lessonsRemaining": 27
    }
  ]
}
```

Если для специальности и года набора группы плана нет, возвращается `hasPlan: false` и пустой массив `disciplines`; клиент в этом случае показывает общий справочник дисциплин.

### 4.6. Создание урока

#### POST `/api/schedule`

Требуется роль `Methodologist` или `Admin`.

**Запрос**

```json
{
  "dayOfWeek": 3,
  "lessonId": 1,
  "groupId": 1,
  "subgroupId": 2,
  "teacherId": 8,
  "cabinetId": 3,
  "disciplineId": 4,
  "semesterNumber": 1
}
```

`subgroupId` необязателен. `null` — урок всей группы, значение — урок конкретной подгруппы. Подгруппа должна существовать и относиться к той же группе, иначе `400`.

В интерфейсе методиста и администратора семестр не выбирается: для нового урока клиент вычисляет `semesterNumber` по курсу группы (`(курс − 1) × 2 + 1`), а при редактировании существующего урока отправляет его прежний семестр.

**Ответ `201 Created`**

```json
{ "id": 10 }
```

**Проверки**

- `dayOfWeek` — от 1 до 7;
- `semesterNumber` — от 1 до 12;
- звонок, группа, преподаватель, аудитория и дисциплина должны существовать;
- звонок должен относиться к корпусу группы;
- аудитория либо не имеет корпуса (данные, созданные до M2), либо относится к корпусу группы;
- в одном слоте не должно быть двух уроков у одной группы, одного преподавателя или одной аудитории — независимо от семестра;
- уроки разных подгрупп одной группы в одном слоте разрешены (параллельные занятия), а урок всей группы конфликтует с любым уроком своей подгруппы;
- если у преподавателя есть типизированные строки нагрузки по дисциплине (M14), урок подгруппы допустим только при строке `Practice` этой подгруппы, а урок всей группы — при строке `Theory` или `Practice` всей группы; иначе `400` с сообщением «Преподаватель не закреплён в нагрузке…». Старые строки без вида занятия по-прежнему разрешают любые уроки дисциплины;
- если у группы есть учебный план, дисциплина должна в него входить, а остаток часов — позволять ещё один урок (1 урок = 2 академических часа). Иначе возвращается `400` с сообщением «Превышен лимит часов по дисциплине согласно учебному плану».

**Ошибки**

| Код | Причина |
|---|---|
| `400 Bad Request` | Некорректные данные, звонок/аудитория другого корпуса или превышен лимит часов |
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

### 4.7. Изменение урока

#### PUT `/api/schedule/{id}`

Тело запроса и правила те же, что у `POST`. Текущий урок исключается из проверки конфликтов и из подсчёта занятых часов, поэтому повторное сохранение без изменений не считается накладкой и не съедает лимит.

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

### 4.8. Генерация черновика расписания

#### POST `/api/schedule/generate-draft`

Требуется роль `Methodologist` или `Admin`. Генератор берёт остаток часов учебного плана по каждой дисциплине, свободные звонки корпуса (уроки 1–8) и свободные ресурсы, после чего возвращает уроки **без записи в БД**.

```json
{
  "groupId": 1,
  "semesterNumber": 1
}
```

**Ответ `200 OK`** (фрагмент)

```json
{
  "groupId": 1,
  "groupNumber": "102",
  "semesterNumber": 1,
  "hasPlan": true,
  "curriculumId": 5,
  "curriculumName": "План 2026",
  "weekStart": "2026-12-07",
  "generatedLessons": [
    {
      "dayOfWeek": 1,
      "lessonId": 1,
      "lessonNumber": 1,
      "timeStart": "09:00",
      "timeEnd": "09:45",
      "disciplineId": 1,
      "discipline": "Математика",
      "teacherId": 25,
      "teacher": "И. И. Иванов",
      "cabinetId": 3,
      "cabinet": "214",
      "groupId": 1,
      "groupNumber": "102",
      "semesterNumber": 1
    }
  ],
  "failedLessons": [
    {
      "disciplineId": 6,
      "discipline": "Физика",
      "requiredLessons": 12,
      "placedLessons": 8,
      "reason": "нет свободных аудиторий"
    }
  ]
}
```

Правила:

- учитываются только дисциплины с ненулевыми часами в выбранном семестре и только **остаток** после уже сохранённых уроков;
- один урок = 2 академических часа;
- занятость проверяется по группе, преподавателю и аудитории одновременно, включая уроки других групп в этом слоте независимо от семестра;
- в редакторе методиста/администратора семестр генерации определяется по курсу группы (1 курс — 1 семестр, 2 курс — 3 семестр и т. д.);
- если места не хватило, дисциплина попадает в `failedLessons` с причиной;
- если все часы уже распределены, возвращается `generatedLessons: []` и пояснение в `message`;
- `400` — нет учебного плана, нет часов в семестре или некорректный семестр.

### 4.9. Пакетное сохранение черновика

#### POST `/api/schedule/save-draft`

Принимает уроки, полученные от генератора, и сохраняет их одной транзакцией. Перед вставкой повторно проверяются ссылки, лимиты часов и конфликты (в том числе внутри пакета).

```json
{
  "lessons": [
    {
      "dayOfWeek": 1,
      "lessonId": 1,
      "groupId": 1,
      "teacherId": 25,
      "cabinetId": 3,
      "disciplineId": 1,
      "semesterNumber": 1
    }
  ]
}
```

**Ответ `201 Created`**

```json
{ "savedCount": 5, "ids": [177, 178, 179, 180, 181] }
```

**Ошибки**

| Код | Причина |
|---|---|
| `400 Bad Request` | Пустой пакет, некорректные ссылки или превышен лимит часов |
| `403 Forbidden` | Недостаточно прав |
| `409 Conflict` | Накладка группы, преподавателя или аудитории (в БД или внутри пакета) независимо от семестра |

При любой ошибке пакет не сохраняется частично.

## 5. Администрирование (M3–M4)

Все изменяющие endpoints раздела требуют роль `Admin`; для остальных ролей возвращается `403 Forbidden`. Чтение справочников (группы, корпуса, специализации, подгруппы) доступно без входа, потому что используется публичным расписанием.

### 5.1. Пользователи

#### GET `/api/users`

```json
[
  {
    "id": 10,
    "login": "ivanov",
    "lastName": "Иванов",
    "firstName": "Иван",
    "patronymic": "Иванович",
    "email": "ivanov@example.local",
    "roleId": 3,
    "role": "Student",
    "createdAt": "2026-12-05T10:00:00Z",
    "fullName": "Иванов Иван Иванович"
  }
]
```

#### GET `/api/users/roles`

Список ролей: `{ "id", "nameRole", "description" }`. Используется формой создания пользователя.

#### POST `/api/users`

```json
{
  "login": "ivanov",
  "password": "Passw0rd!",
  "lastName": "Иванов",
  "firstName": "Иван",
  "patronymic": "Иванович",
  "email": "ivanov@example.local",
  "roleId": 3
}
```

**Ответ `201 Created`** — созданный пользователь. Пароль хранится только как BCrypt-хэш.

**Ошибки**

| Код | Причина |
|---|---|
| `400 Bad Request` | Пустые обязательные поля, неизвестная роль или занятый логин (без учёта регистра) |

#### PUT `/api/users/{id}`

Тело совпадает с `POST`. Если `password` пустой или отсутствует, пароль не меняется. Ответ `200 OK`.

#### DELETE `/api/users/{id}?cascade=true`

Удаляет пользователя. Зависимости: refresh-сессии и уроки, где пользователь указан преподавателем. Без каскада при их наличии — `409`.

Администратора и собственную учётную запись удалить нельзя: возвращается `400 Bad Request` с сообщением «Вы не можете удалить администратора». Это защищает систему от потери единственного управляющего.

### 5.2. Звонки

#### GET `/api/lessontimes?corpusId=1`

Возвращает звонки корпуса: `{ "id", "corpusId", "corpusName", "numberLesson", "timeStart", "timeEnd" }`.

#### POST `/api/lessontimes`

```json
{
  "corpusId": 1,
  "numberLesson": "3",
  "timeStart": "11:00",
  "timeEnd": "11:45"
}
```

**Ответ `201 Created`** — созданный звонок.

**Проверки:** корпус существует, номер урока заполнен и уникален внутри корпуса, время в формате `HH:mm`, окончание позже начала.

#### PUT `/api/lessontimes/{id}`

Тело и правила совпадают с `POST`; ответ `200 OK`.

#### DELETE `/api/lessontimes/{id}?cascade=true`

Зависимость — уроки расписания. Без каскада при их наличии — `409`.

### 5.3. Учебные планы

План состоит из заголовка (`curriculum`), строк-дисциплин (`curriculum_item`) и часов по семестрам (`curriculum_semester_load`). В строке плана хранится полная раскладка нагрузки из Excel: общая нагрузка (F), самостоятельная работа (G), всего занятий (H), теория (I), лабораторные и практические (J), курсовые (K), практики (L), консультации (M) и промежуточная аттестация (N). Итог плана (`curriculum.total_load`) берётся из строки exact «Всего» листа Excel и может отличаться от суммы строк (например, 5940 ч. с промежуточной и государственной аттестацией).

#### GET `/api/curricula`

```json
[
  {
    "id": 1,
    "specializationId": 3,
    "specializationName": "Информационные системы и программирование",
    "year": 2026,
    "name": "Базовый план",
    "itemCount": 4,
    "totalHours": 720
  }
]
```

#### GET `/api/curricula/{id}`

Возвращает заголовок и массив `items`:

```json
{
  "id": 1,
  "specializationId": 3,
  "specializationName": "Информационные системы и программирование",
  "year": 2026,
  "name": "Базовый план",
  "itemCount": 1,
  "totalHours": 180,
  "items": [
    {
      "id": 5,
      "index": 1,
      "code": "ОУД.01",
      "disciplineId": 2,
      "disciplineName": "Математика",
      "isSubgrouped": true,
      "semesterLoads": [
        { "id": 7, "semesterNumber": 1, "hours": 100, "isExam": false, "isTest": false, "isDiffTest": false },
        { "id": 8, "semesterNumber": 2, "hours": 80, "isExam": true, "isTest": false, "isDiffTest": false }
      ],
      "totalLoad": 180,
      "independentWork": 0,
      "totalClasses": 180,
      "theory": 120,
      "labs": 60,
      "coursework": 0,
      "practice": 0,
      "consultations": 0,
      "attestation": 0,
      "semesterTotal": 180,
      "totalHours": 180,
      "loadsSummary": "1 сем.: 100 ч., 2 сем.: 80 ч."
    }
  ]
}
```

`totalHours` строки равен `totalLoad`, если он задан, иначе сумме часов по семестрам. `hasConvergenceWarning` сигнализирует, что сумма семестров, самостоятельной работы, консультаций и аттестации не совпадает с общей нагрузкой из Excel.

#### POST `/api/curricula`

```json
{
  "specializationId": 3,
  "year": 2026,
  "name": "Базовый план"
}
```

Год набора — от 2000 до 2100. `name` необязателен. Ответ `201 Created` — детали плана.

#### PUT `/api/curricula/{id}`

Тело совпадает с `POST`; ответ `200 OK` — детали плана.

#### POST `/api/curricula/{id}/items`

```json
{
  "index": 1,
  "code": "ОУД.01",
  "disciplineId": 2,
  "isSubgrouped": true,
  "semesterLoads": [
    { "semesterNumber": 1, "hours": 100, "isExam": false, "isTest": false, "isDiffTest": false },
    { "semesterNumber": 2, "hours": 80, "isExam": true, "isTest": false, "isDiffTest": false }
  ],
  "totalLoad": 180,
  "independentWork": 0,
  "totalClasses": 180,
  "theory": 120,
  "labs": 60,
  "coursework": 0,
  "practice": 0,
  "consultations": 0,
  "attestation": 0
}
```

`code` необязателен: это индекс дисциплины из учебного плана (`ОУД.01`, `СГ.02`, `МДК.01.01`). При импорте из Excel заполняется автоматически. `isSubgrouped` включает для дисциплины параллельные уроки подгрупп 1 и 2 в редакторе расписания, а также удвоение лабораторных/практических часов в нагрузке преподавателя: при `isSubgrouped = true` к базовой нагрузке строки добавляется `labs` (например, 30 ч. → 60 ч.). Поля нагрузки необязательны: нули не затирают уже сохранённую раскладку при ручном редактировании. `isSubgrouped` сохраняется и возвращается в `GET /api/curricula/{id}`.

**Ответ `201 Created`** — строка плана.

**Проверки:** порядковый номер положителен и уникален в плане, дисциплина существует и ещё не добавлена, семестр — от 1 до 12, часы неотрицательны и не дублируются по семестру.

#### PUT `/api/curricula/items/{itemId}`

Тело совпадает с добавлением строки. Часы по семестрам заменяются целиком. Ответ `200 OK`.

#### DELETE `/api/curricula/items/{itemId}`

Удаляет строку и её семестровые нагрузки. Ответ `204 No Content`.

#### DELETE `/api/curricula/{id}?cascade=true`

Зависимости: строки плана и семестровые нагрузки. Без каскада при их наличии — `409`.

#### POST `/api/curricula/import?curriculumId={id}`

Принимает `multipart/form-data` с полем `file` (`.xlsx`, до 10 МБ). В базу ничего не записывает — возвращает предпросмотр распознанных строк.

Парсер ищет строку заголовка с «Индекс», «Наименование» и колонками вида «1 семестр», «2 семестр» (в том числе объединённые ячейки и сдвинутые заголовки), затем читает строки с индексами СПО: `О`, `ОУД`, `СГ`, `ОГСЭ`, `ЕН`, `ОП`, `ПМ`, `МДК`, `УП`, `ПП`, `ПДП` и числовыми частями через точку (`ОУД.01`, `СГ.02`, `ОП.03`, `МДК.01.01`, `ПП.02`).

Служебные строки в предпросмотр не попадают: нумерация колонок (`1`, `2`, `7,10`), заголовки, итоги (`Всего`, `Итого`), названия циклов и модулей (`Общие дисциплины`, `Профессиональный цикл`, `... цикл`, `... модули`), строки промежуточной и государственной аттестации, консультаций и самостоятельной работы. `ПМ.xx` считается контейнером и пропускается, если у него есть дочерние `МДК`/`УП`/`ПП`, чтобы не дублировать часы. «Классные часы» и «Разговоры о важном» остаются отдельными дисциплинами.

Колонки нагрузки и семестры определяются по заголовкам, а не по жёстким номерам: F — общая нагрузка, G — самостоятельная работа, H — всего занятий, I — теория, J — лабораторные и практические, K — курсовые, L — практики, M — консультации, N — промежуточная аттестация, O–V — семестры 1–8. Формы аттестации из колонок «Экзамены», «Зачёты» и «Дифференцированные зачёты» (можно списком: `3,5,7`) проставляются флагами `isExam`, `isTest`, `isDiffTest` в соответствующих семестрах.

Итог плана (`totalHours`) берётся из строки exact «Всего» и учитывает промежуточную и государственную аттестацию. `semesterTotal` — сумма часов по семестрам, `rowTotalLoad` — сумма колонки F. Если сумма семестров, самостоятельной работы, консультаций и аттестации по строке не совпадает с общей нагрузкой F, добавляется предупреждение, а строка в предпросмотре подсвечивается красным.

Если индекс похож на дисциплину, но не соответствует формату, строка попадает в ответ с `isRecognized: false` и сообщением `Неверный формат индекса`. Количество отфильтрованных служебных строк возвращается в `ignoredCount`.

```json
{
  "fileName": "plan.xlsx",
  "sheetName": "Учебный план",
  "curriculumId": 1,
  "recognizedCount": 1,
  "skippedCount": 1,
  "ignoredCount": 14,
  "totalHours": 78,
  "semesterTotal": 72,
  "rowTotalLoad": 78,
  "warnings": [
    "Не распознано строк: 1. Проверьте выделенные строки.",
    "Служебных строк пропущено: 14."
  ],
  "rows": [
    {
      "rowNumber": 4,
      "index": "ОУД.01",
      "name": "Русский язык",
      "isRecognized": true,
      "message": null,
      "totalLoad": 78,
      "independentWork": 0,
      "totalClasses": 72,
      "theory": 72,
      "labs": 0,
      "coursework": 0,
      "practice": 0,
      "consultations": 0,
      "attestation": 6,
      "semesterTotal": 72,
      "totalHours": 78,
      "semesterHours": [
        { "semesterNumber": 1, "hours": 34, "isExam": false, "isTest": false, "isDiffTest": false },
        { "semesterNumber": 2, "hours": 38, "isExam": true, "isTest": false, "isDiffTest": false }
      ]
    },
    {
      "rowNumber": 7,
      "index": "???",
      "name": "Неизвестная дисциплина",
      "isRecognized": false,
      "message": "Неверный формат индекса",
      "totalLoad": 0,
      "semesterTotal": 30,
      "totalHours": 30,
      "semesterHours": [
        { "semesterNumber": 1, "hours": 30, "isExam": false, "isTest": false, "isDiffTest": false }
      ]
    }
  ]
}
```

Ошибки чтения файла или отсутствие заголовков — `400 Bad Request` с `message`.

#### POST `/api/curricula/import/confirm`

Сохраняет только распознанные строки предпросмотра. Дисциплины ищутся по названию без учёта регистра и внешних пробелов; отсутствующие создаются автоматически. Одинаковые названия (например, «Учебная практика» в разных модулях) допустимы, если различаются индексы `code`; повтор одного и того же индекса — `400`.

```json
{
  "curriculumId": 1,
  "replaceExisting": true,
  "totalLoad": 78,
  "items": [
    {
      "rowNumber": 4,
      "code": "ОУД.01",
      "name": "Русский язык",
      "totalLoad": 78,
      "independentWork": 0,
      "totalClasses": 72,
      "theory": 72,
      "labs": 0,
      "coursework": 0,
      "practice": 0,
      "consultations": 0,
      "attestation": 6,
      "semesterLoads": [
        { "semesterNumber": 1, "hours": 34, "isExam": false, "isTest": false, "isDiffTest": false },
        { "semesterNumber": 2, "hours": 38, "isExam": true, "isTest": false, "isDiffTest": false }
      ]
    }
  ]
}
```

`replaceExisting: true` удаляет текущие строки плана перед вставкой. Если в плане уже есть строки, а замена выключена — `400`. `totalLoad` сохраняется в заголовок плана как итог из Excel; если не передан, итог считается по строкам. Ответ:

```json
{
  "curriculumId": 1,
  "itemCount": 1,
  "createdDisciplines": 1,
  "totalHours": 78
}
```

### 5.4. Специализации

#### GET `/api/specializations`

```json
[
  {
    "id": 3,
    "codeSpecialization": "09.02.07",
    "nameSpecialization": "Информационные системы и программирование"
  }
]
```

Чтение доступно без авторизации.

#### GET `/api/specializations/{id}`

Возвращает одну специализацию. Ответ `404`, если запись не найдена.

#### POST `/api/specializations`

```json
{
  "codeSpecialization": "23.02.06",
  "nameSpecialization": "Организация перевозок и управление на транспорте"
}
```

**Ответ `201 Created`** — созданная специализация.

**Проверки:** код и название обязательны, код уникален.

#### PUT `/api/specializations/{id}`

Тело совпадает с `POST`; ответ `200 OK`.

#### GET `/api/specializations/{id}/dependencies`

Возвращает зависимости удаления: группы и учебные планы.

```json
{
  "count": 3,
  "details": "групп: 2, учебных планов: 1"
}
```

#### DELETE `/api/specializations/{id}?cascade=true`

Без каскада при наличии групп или учебных планов — `409`. С каскадом удаляются группы (вместе с подгруппами и уроками расписания) и учебные планы (вместе со строками и семестровыми нагрузками). Ответ `204 No Content`.

### 5.5. Подгруппы

#### GET `/api/subgroups?groupId=5`

```json
[
  {
    "id": 1,
    "groupId": 5,
    "groupNumber": "100",
    "numberSubgroup": "1"
  }
]
```

Параметр `groupId` необязателен. Чтение доступно без авторизации.

#### POST `/api/subgroups`

```json
{
  "groupId": 5,
  "numberSubgroup": "1"
}
```

**Ответ `201 Created`** — созданная подгруппа.

**Проверки:** группа существует, номер подгруппы обязателен и уникален внутри группы.

#### PUT `/api/subgroups/{id}`

Тело совпадает с `POST`; ответ `200 OK`.

#### GET `/api/subgroups/{id}/dependencies`

Возвращает `{ "count": 0, "details": "" }`: в текущей версии расписания подгруппы ещё не используются.

#### DELETE `/api/subgroups/{id}`

Удаляет подгруппу. Ответ `204 No Content`.

### 5.6. Типы кабинетов

#### GET `/api/cabinets/types`

```json
[
  { "id": 1, "nameTypeCabinet": "Лекционная" }
]
```

Справочник используется выпадающим списком в форме кабинета. Чтение доступно без авторизации.

### 5.7. Расписание для администратора

`POST /api/schedule` и `PUT /api/schedule/{id}` разрешены ролям `Methodologist` и `Admin`. Администратор открывает тот же редактор расписания из своей панели; ответы и проверки конфликтов совпадают с разделом 4.

### 5.8. Сообщения преподавателей методистам

Сообщения хранятся в таблице `note`: отправитель, получатель, текст, дата создания и статус (`0` — не прочитано, `1` — прочитано).

#### GET `/api/notes/recipients`

Доступно роли `Teacher`. Возвращает список методистов, которым можно написать.

```json
[
  { "id": 2, "fullName": "Сидорова О. П." }
]
```

#### POST `/api/notes`

Доступно роли `Teacher`.

```json
{
  "recipientId": 2,
  "text": "Нужно перенести занятие в среду."
}
```

**Ответ `201 Created`**

```json
{
  "id": 1,
  "senderId": 5,
  "senderName": "Иванова Е. А.",
  "recipientId": 2,
  "recipientName": "Сидорова О. П.",
  "text": "Нужно перенести занятие в среду.",
  "createdAt": "2026-12-15T10:20:00Z",
  "isRead": false
}
```

**Проверки:** получатель существует и имеет роль `Methodologist`, текст не пустой. Иначе `400 Bad Request`.

#### GET `/api/notes/sent`

Доступно роли `Teacher`. Возвращает сообщения текущего преподавателя в порядке убывания даты.

#### GET `/api/notes/inbox`

Доступно ролям `Methodologist` и `Admin`. Возвращает входящие текущего пользователя и число непрочитанных — для красной точки в шапке.

```json
{
  "unreadCount": 1,
  "notes": [
    {
      "id": 1,
      "senderId": 5,
      "senderName": "Иванова Е. А.",
      "recipientId": 2,
      "recipientName": "Сидорова О. П.",
      "text": "Нужно перенести занятие в среду.",
      "createdAt": "2026-12-15T10:20:00Z",
      "isRead": false
    }
  ]
}
```

#### GET `/api/notes/unread-count`

Доступно ролям `Methodologist` и `Admin`.

```json
{ "count": 1 }
```

#### POST `/api/notes/{id}/read`

Отмечает сообщение прочитанным. Доступно получателю с ролью `Methodologist` или `Admin`; чужое сообщение возвращает `404 Not Found`.

```json
{ "id": 1, "isRead": true }
```

### 5.9. Нагрузка преподавателей (M10–M14)

Доступно ролям `Methodologist` и `Admin`. Закрепление дисциплины учебного плана за преподавателем задаёт допустимых преподавателей в редакторе расписания и итоговую нагрузку. Явное закрепление дисциплины важнее общего допуска преподавателя по специальности: оно разрешает уроки и для групп другой специальности. В поле `curriculumName` выводится название плана (если задано) и код специальности с годом набора, например `09.02.07 · 2026`.

С M14 одна дисциплина может быть разбита на строки по виду занятия и подгруппе:

- `lessonType = "Theory"` (id `1` в `type_lessons`) — теория для всей группы, `subgroupId` не указывается;
- `lessonType = "Practice"` (id `2`) — практика всей группы при `isSubgrouped = false` либо практика конкретной подгруппы при `isSubgrouped = true` (обязателен `subgroupId`);
- пустой `lessonType` — старая строка «дисциплина целиком»; её поведение, расчёт часов и `hoursLabel` не изменились.

#### GET `/api/workloads?teacherId=1&disciplineId=2&curriculumId=3`

Фильтры необязательны. Для старой строки без вида занятия сервер рассчитывает часы по строке учебного плана:

- база — `totalLoad` строки, иначе сумма часов по семестрам, иначе сумма видов нагрузки;
- если `isSubgrouped = true`, лабораторные/практические часы (`labs`) удваиваются: `total = base + labs` (например, 30 → 60 ч.);
- если строка плана не найдена, возвращается сохранённое `totalQuantityHours` без признака подгрупп.

Для типизированной строки (`lessonType = "Theory"` или `"Practice"`) возвращается сохранённое `totalQuantityHours` именно этой строки, а также `lessonType`, `lessonTypeName` («Теория»/«Практика»), `subgroupId`, `subgroupNumber`, `isSubgrouped` и `hoursLabel` вида «Теория — 20 ч (вся группа)» или «Практика — 30 ч (подгруппа 1)». Поэтому у дисциплины с `Theory = 20`, `Labs = 30`, `IsSubgrouped = true` три строки (теория и две практики подгрупп) дают 20 + 30 + 30 = 80 ч.

Пример ответа для типизированных строк:

```json
[
  {
    "id": 7,
    "teacherId": 1,
    "teacherName": "Иванов И. И.",
    "disciplineId": 2,
    "disciplineName": "Математика",
    "curriculumId": 3,
    "curriculumName": "09.02.07 · 2026",
    "groupId": 1,
    "groupName": "101",
    "totalQuantityHours": 20,
    "isSubgrouped": true,
    "practicalHours": 30,
    "baseHours": 20,
    "lessonType": "Theory",
    "lessonTypeName": "Теория",
    "subgroupId": null,
    "subgroupNumber": "",
    "hoursLabel": "Теория — 20 ч (вся группа)"
  }
]
```

Для старой строки поля `lessonType`, `lessonTypeName` пустые, `subgroupId = null`, а `hoursLabel` сохраняет прежний формат: `"60 ч. · по подгруппам"` или `"30 ч."`.

#### POST `/api/workloads`

Старый формат (без вида занятия) сохраняет прежнее поведение:

```json
{
  "teacherId": 1,
  "disciplineId": 2,
  "curriculumId": 3,
  "groupId": 1,
  "totalQuantityHours": 30
}
```

Типизированная строка:

```json
{
  "teacherId": 2,
  "disciplineId": 2,
  "curriculumId": 3,
  "groupId": 1,
  "lessonType": "Practice",
  "subgroupId": 1
}
```

Правила и проверки M14:

- `lessonType` принимает `Theory`/`Practice` (также русские «Теория»/«Практика»); неизвестное значение — `400`.
- Для `Theory` `subgroupId` запрещён. Для `Practice` при `isSubgrouped = true` подгруппа обязательна и должна относиться к группе; при `isSubgrouped = false` подгруппа запрещена.
- Плановые часы берутся из строки учебного плана: теория — `Theory`; практика — `Labs` на каждую подгруппу (при `isSubgrouped = true` суммарно по двум подгруппам `Labs × 2`).
- `totalQuantityHours` необязателен: по умолчанию берётся остаток лимита. Сумма уже созданных строк той же дисциплины, плана, группы, вида занятия и подгруппы учитывается накопительно; запрос сверх остатка (или при нулевом плане по виду занятия) отклоняется `400` с сообщением «Превышен лимит часов…». Лимит плана действует отдельно для каждой группы.
- Повторное закрепление того же преподавателя на ту же дисциплину, план, группу, вид занятия и подгруппу — `409 Conflict`.
- **Ответ `201 Created`** — созданная строка с полями `lessonType`, `lessonTypeName`, `subgroupId`, `subgroupNumber`, `totalQuantityHours`, `isSubgrouped` и `hoursLabel`.

Старый формат без `lessonType`: если для дисциплины, плана и группы найдена строка плана, `totalQuantityHours` вычисляется сервером (с удвоением `labs` при `isSubgrouped = true`); переданное значение используется только как запасное. Повторное закрепление той же дисциплины за преподавателем в том же плане — `409 Conflict`.

#### DELETE `/api/workloads/{id}`

Удаляет закрепление (в том числе отдельную строку теории или практики подгруппы). Ответ `204 No Content`.

#### GET `/api/workloads/specializations?teacherId=1`

Возвращает допуски преподавателей к специальностям. Если у преподавателя есть хотя бы один допуск, расписание и lookup преподавателей разрешают его только для групп этих специальностей — кроме случая, когда дисциплина явно закреплена за ним в нагрузке (`workload`): такое закрепление важнее допуска по специальности.

#### POST `/api/workloads/specializations`

```json
{ "teacherId": 1, "specializationId": 3 }
```

**Ответ `201 Created`**. Повторный допуск — `409 Conflict`.

#### DELETE `/api/workloads/specializations/{id}`

Удаляет допуск. Ответ `204 No Content`.

В интерфейсе администратора страница «Нагрузка» позволяет выбрать группу, вид занятия и подгруппу для практики, показывает все строки дисциплины (теорию и практику по подгруппам с разными преподавателями), суммарные часы по выбранной дисциплине и понятное сообщение сервера при превышении лимита. Редактор расписания фильтрует преподавателей по виду занятия и подгруппе. Кабинет преподавателя выводит итоговые часы и маркер «по подгруппам».

## 6. Планируемые endpoints

| Метод | Endpoint | Назначение |
|---|---|---|
| DELETE | `/api/schedule/{id}` | Отмена пары |
| GET | `/api/schedule/conflicts` | Массовая проверка конфликтов |
| POST | `/api/schedule/versions` | Создание версии |
| POST | `/api/schedule/versions/{id}/publish` | Публикация версии |
| POST | `/api/replacements` | Оформление замены |
| GET | `/api/reports/workload` | Отчёт по нагрузке |
| GET | `/api/reports/cabinets` | Отчёт по занятости аудиторий |

## 7. Коды ошибок

| Код | Значение |
|---|---|
| `200 OK` | Успех |
| `201 Created` | Объект создан (урок, пользователь, звонок, учебный план, строка плана, специализация, подгруппа) |
| `204 No Content` | Успех без тела (logout, удаление) |
| `400 Bad Request` | Некорректные данные или дубликат |
| `401 Unauthorized` | Нет, неверный или просроченный токен |
| `403 Forbidden` | Недостаточно прав (роль не подходит) |
| `404 Not Found` | Объект не найден |
| `409 Conflict` | Накладка расписания или связанные записи при удалении |
| `500 Internal Server Error` | Внутренняя ошибка |

## 8. Пример запроса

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
