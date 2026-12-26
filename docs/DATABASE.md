# База данных

## 1. Общие сведения

- СУБД: **PostgreSQL 16+**;
- ORM: **Entity Framework Core 10**;
- доступ: `ARK_Infrastructure/Data/AppDbContext.cs`;
- миграции: `ARK_Infrastructure/Migrations`;
- соглашение об именовании: `snake_case`, таблица `group_` — из-за зарезервированного слова `group`.

## 2. Текущая схема

На данный момент модель содержит справочники, пользователей и сессии, подгруппы, звонки (`lessons`), недельную сетку расписания (`schedule_entry`), особые события практики и экзамена (`schedule_special_entry`, `schedule_special_assistant`), нормализованный учебный план (`curriculum`, `curriculum_item`, `semester_load`), нагрузку преподавателей и классных руководителей групп (`class_teacher`).

```mermaid
erDiagram
    roles ||--o{ users : "id_role"
    users ||--o{ user_session : "user_id"
    corpus ||--o{ group_ : "corpus"
    course ||--o{ group_ : "course"
    specialization ||--o{ group_ : "specialization"
    group_ ||--o{ subgroup : "group_"
    group_ ||--o| class_teacher : "group_"
    users ||--o{ class_teacher : "teacher"
    corpus ||--o{ cabinet : "corpus"
    type_cabinet ||--o{ cabinet : "type_cabinet"
    corpus ||--o{ lessons : "corpus"
    lessons ||--o{ schedule_entry : "lesson"
    group_ ||--o{ schedule_entry : "group_"
    users ||--o{ schedule_entry : "teacher"
    cabinet ||--o{ schedule_entry : "cabinet"
    discipline ||--o{ schedule_entry : "discipline"
    specialization ||--o{ curriculum : "specialization"
    curriculum ||--o{ curriculum_item : "curriculum"
    discipline ||--o{ curriculum_item : "discipline"
    curriculum_item ||--o{ semester_load : "curriculum_item"

    roles {
        int id_role PK
        varchar name_role
        text description
    }
    users {
        int id_users PK
        int id_role FK
        varchar last_name
        varchar first_name
        varchar patronymic
        varchar email
        varchar login
        varchar pass_hash
        timestamp created_at
    }
    user_session {
        int id_session PK
        int user_id FK
        varchar refresh_token_hash
        timestamp expires_at
        bool revoked
        bool remember_me
        timestamp revoked_at
        text replaced_by_token_hash
        timestamp created_at
    }
    corpus {
        int id_corpus PK
        varchar name_corpus
        text description
    }
    course {
        int id_course PK
        varchar name_course
    }
    specialization {
        int id_specialization PK
        varchar code_specialization
        varchar name_specialization
    }
    group_ {
        int id_group PK
        int corpus FK
        int specialization FK
        int course FK
        varchar number_group
        date year_admission
    }
    subgroup {
        int id_subgroup PK
        int group_ FK
        varchar num_subgroup
    }
    cabinet {
        int id_cabinet PK
        int corpus FK
        int type_cabinet FK
        varchar num_cab
    }
    type_cabinet {
        int id_type_cabinet PK
        varchar name_type_cabinet
    }
    discipline {
        int id_discipline PK
        varchar name_discipline
    }
    lessons {
        int id_lesson PK
        varchar number_lessons
        time time_start
        time time_end
        int corpus FK
    }
    schedule_entry {
        int id_entry PK
        int day_of_week
        int lesson FK
        int group_ FK
        int teacher FK
        int cabinet FK
        int discipline FK
        int semester_number
        timestamp created_at
        timestamp updated_at
    }
    curriculum {
        int id_curriculum PK
        int specialization FK
        int year
        varchar name
        timestamp created_at
    }
    curriculum_item {
        int id_curriculum_item PK
        int curriculum FK
        int discipline FK
        int idx
        bool is_subgrouped
        int labs
    }
    semester_load {
        int id_semester_load PK
        int curriculum_item FK
        int semester_number
        int hours
    }
```

### 2.1. Соответствие сущностей и таблиц

| Сущность | Таблица | Проект |
|---|---|---|
| `Role` | `roles` | `ARK_Domain` |
| `User` | `users` | `ARK_Domain` |
| `UserSession` | `user_session` | `ARK_Domain` |
| `Corpus` | `corpus` | `ARK_Domain` |
| `Course` | `course` | `ARK_Domain` |
| `Specialization` | `specialization` | `ARK_Domain` |
| `Group` | `group_` | `ARK_Domain` |
| `Cabinet` | `cabinet` | `ARK_Domain` |
| `TypeCabinet` | `type_cabinet` | `ARK_Domain` |
| `Discipline` | `discipline` | `ARK_Domain` |
| `Lesson` | `lessons` | `ARK_Domain` |
| `ScheduleEntry` | `schedule_entry` | `ARK_Domain` |
| `ScheduleSpecialEntry` | `schedule_special_entry` | `ARK_Domain` |
| `ScheduleSpecialAssistant` | `schedule_special_assistant` | `ARK_Domain` |
| `Curriculum` | `curriculum` | `ARK_Domain` |
| `CurriculumItem` | `curriculum_item` | `ARK_Domain` |
| `SemesterLoad` | `semester_load` | `ARK_Domain` |
| `ClassTeacher` | `class_teacher` | `ARK_Domain` |

### 2.2. Миграции

| Миграция | Что делает |
|---|---|
| `InitDb` | Пустая |
| `AddGroups` | Создаёт `corpus`, `course`, `specialization`, `group_` |
| `AddDictionaries` | Создаёт `cabinet`, `discipline` |
| `AlignCabinetSchema` | Приводит `cabinet` к целевой схеме, создаёт `type_cabinet`, добавляет `corpus.description` |
| `AddUserSessions` | Идемпотентно создаёт `users`, `roles`, `user_session`; добавляет `remember_me`, `revoked_at`, `replaced_by_token_hash`, индексы |
| `AddScheduleModule` | Идемпотентно создаёт `schedule_entry`, приводит `lessons` к модели звонков, добавляет уникальный индекс слота |
| `AddAdminArea` | Идемпотентно превращает legacy `curriculum` в заголовок плана, создаёт `curriculum_item` и `semester_load` |
| `AddAdminRefinements` | Идемпотентно создаёт/дополняет `subgroup`, добавляет FK на `group_` и уникальный индекс `(group_, num_subgroup)` |
| `AddScheduleSemester` | Идемпотентно добавляет `schedule_entry.semester_number`, пересоздаёт уникальный индекс слота с учётом семестра и индекс для подсчёта часов |
| `AddSubgroupsSearchAndNotes` | Добавляет `schedule_entry.subgroup` (FK на `subgroup`), признак подгрупп строки плана и таблицу `note`, перестраивает уникальный индекс слота для параллельных подгрупп |
| `AddIsSubgroupedToCurriculumItem` | Переименовывает `curriculum_item.is_split_into_subgroups` в `is_subgrouped` (свойство `CurriculumItem.IsSubgrouped`) |
| `SeedWorkloadLessonTypes` | Идемпотентно заполняет `type_lessons` строками `1 — Теория`, `2 — Практика` и синхронизирует последовательность |
| `AddWorkloadSemesterNumber` | Удаляет устаревший FK `workload_semester_fkey`; существующая колонка `workload.semester` начинает хранить номер семестра `1`–`12` (`Workload.SemesterNumber`) |
| `AddScheduleSpecialEntries` | Создаёт таблицу `schedule_special_entry` для букв практики и экзамена с уникальным индексом слота группы и индексом аудитории |
| `AddRvAndClassTeachers` | Добавляет `discipline.is_rv` (boolean, default `false`), создаёт таблицу `class_teacher` (уникальный индекс по группе) и идемпотентно добавляет дисциплину «Разговоры о важном» |
| `AddExamStaffAndReplacements` | Добавляет `schedule_special_entry.discipline` и `teacher` (nullable FK), `schedule_entry.replacement_teacher` (nullable FK на `users`, `RESTRICT`), создаёт таблицу ассистентов экзамена `schedule_special_assistant` и индексы для выборок по дате/преподавателю |

> **Важно:** миграция `AddUserSessions` рассчитана и на чистую базу, и на базу с уже существующими таблицами `users`/`roles` из исходной схемы. На чистой базе после `dotnet ef database update` таблицы аутентификации уже существуют, но пусты. Демонстрационные пользователи создаются скриптом `scripts/seed_demo_users.sql`.

### 2.3. Расписание M2

Модуль M2 не использует унаследованные таблицы `schedule`, `schedule_version` и `workload`: они остаются в базе как историческая схема. Новая сетка хранится в `schedule_entry` и ссылается на существующий справочник звонков `lessons`.

- `lessons` — 8 звонков на каждый корпус. `number_lessons` хранится строкой, `time_start`/`time_end` — как `time`; корпус задаётся полем `corpus`.
- `schedule_entry` — одна пара: `day_of_week` (ISO, 1–7), `lesson`, `group_`, `teacher`, `cabinet`, `discipline`, `semester_number`.
- Внешние ключи: `lesson → lessons`, `group_ → group_`, `teacher → users`, `cabinet → cabinet`, `discipline → discipline`.
- Уникальный индекс `(day_of_week, lesson, group_, semester_number)` не даёт группе иметь две пары в одном слоте одного семестра. Накладки преподавателя и аудитории проверяются в приложении до сохранения.
- Индекс `(group_, discipline, semester_number)` ускоряет подсчёт занятых часов при проверке учебного плана.
- `created_at` заполняется при создании, `updated_at` — при изменении урока.
- Миграция идемпотентна: `lessons` уже существует в исходной БД, поэтому `Up` создаёт только недостающие объекты, а `Down` намеренно не удаляет `lessons`.

Демонстрационные данные: `scripts/seed_bell_schedule.sql` (звонки по корпусам) и `scripts/seed_schedule_demo.sql` (преподаватели, аудитории, дисциплины и 175 пар).

### 2.4. Учебные планы M3

Исходная таблица `curriculum` была плоским списком «корпус + курс + специальность + дисциплина + семестр + часы» и на момент M3 была пуста. Миграция `AddAdminArea` переиспользует её как заголовок плана и выносит строки в две нормализованные таблицы.

- `curriculum` — специальность (`specialization`), год набора (`year`), необязательное название (`name`), дата создания (`created_at`). Старые колонки `corpus`, `course`, `discipline`, `semester_number`, `quantity_hours` удаляются.
- `curriculum_item` — строка плана: ссылка на `curriculum`, дисциплина и порядковый номер `idx`. Уникальный индекс `(curriculum, idx)` и проверка уникальности дисциплины в плане выполняются приложением.
- `semester_load` — часы строки плана по семестру (1–12). Уникальный индекс `(curriculum_item, semester_number)`.
- Внешние ключи: `curriculum → specialization`, `curriculum_item → curriculum/discipline`, `semester_load → curriculum_item`.
- Миграция идемпотентна: на существующей БД она добавляет недостающие колонки/таблицы, на чистой — создаёт целевую схему. `Down` возвращает плоскую структуру `curriculum`, не удаляя таблицу.

### 2.5. Подгруппы M4

Таблица `subgroup` присутствует в исходной схеме и раньше не использовалась приложением. В M4 она подключена к модели:

- `subgroup` — подгруппа учебной группы: `id_subgroup`, `group_` (FK на `group_`), `num_subgroup`.
- Уникальный индекс `(group_, num_subgroup)` не даёт создать две одинаковые подгруппы в одной группе.
- Внешний ключ `group_ → group_(id_group)` использует `RESTRICT`: при удалении группы приложение сначала удаляет её подгруппы.
- Миграция `AddAdminRefinements` идемпотентна: на существующей базе она не пересоздаёт legacy-таблицу, а добавляет недостающие колонки, ограничение и индекс.
- Специализации (`specialization`) уже существуют в исходной схеме; M4 добавляет для них API CRUD и учитывает группы и учебные планы при проверке зависимостей.

### 2.6. Связка расписания с учебным планом M5

В M5 уроки расписания получили семестр и проверяются по часам плана:

- `schedule_entry.semester_number` — номер семестра (1–12). Существующие уроки миграция переводит в первый семестр (`DEFAULT 1`). Редактор расписания не выбирает семестр вручную: новому уроку он назначается по курсу группы (1 курс — 1 семестр, 2 курс — 3 семестр и т. д.), существующему — сохраняется.
- План группы ищется по специальности группы и году её набора: `curriculum.specialization = group_.specialization` и `curriculum.year = EXTRACT(YEAR FROM group_.year_admission)`.
- Плановые часы берутся из `semester_load` для дисциплины и семестра; занятые часы считаются как `COUNT(schedule_entry)` (один урок = один час).
- Один урок = один академический час (`CurriculumValidationService.AcademicHoursPerLesson = 1`). Коэффициент задан в доменном сервисе.
- Если плана для специальности и года нет, ограничение не применяется; если дисциплина отсутствует в плане или часы на семестр не выделены, создание урока блокируется.
- Миграция `AddScheduleSemester` идемпотентна: добавляет колонку и индексы, не удаляя данные.
- Накладки группы, преподавателя и аудитории в одном слоте проверяются приложением независимо от семестра: редактор методиста/администратора показывает уроки всех семестров вместе.
- Генератор черновика M6 не меняет схему: он читает план, уроки, звонки, преподавателей и аудитории, а результат сохраняет обычными строками `schedule_entry`.
- Кабинет преподавателя M7 тоже не меняет схему: личное расписание собирается из `schedule_entry`, `lessons`, `group_`, `cabinet` и `discipline`. Статистика пар и часов считается на клиенте из времени звонков и не хранится.

### 2.7. Подгруппы в плане и нагрузка M12–M13

- `curriculum_item.is_subgrouped` (`CurriculumItem.IsSubgrouped`, boolean, default `false`) — дисциплина делится на подгруппы. Миграция `AddSubgroupsSearchAndNotes` создала колонку как `is_split_into_subgroups`, миграция `AddIsSubgroupedToCurriculumItem` переименовала её в `is_subgrouped` без потери данных. Вместе с признаком в строке плана хранятся часы `labs` (лабораторные и практические, колонка J Excel) и остальная раскладка нагрузки.
- `schedule_entry.subgroup` — необязательная ссылка на `subgroup`. `NULL` означает урок всей группы. Уникальный индекс слота `(date_, lesson, group_, subgroup, semester_number)` допускает параллельные уроки разных подгрупп в одном слоте; отдельный частичный индекс `ux_schedule_entry_group_slot_whole` запрещает две пары всей группы в одном слоте. Урок всей группы конфликтует с любой подгруппой своей группы (проверка в `ScheduleConflictChecker`).
- `workload` — закрепление дисциплины учебного плана за преподавателем (`users`, `discipline`, `curriculum`, `group_`, `subgroup`, `total_quantity_hours`). Часы в API рассчитываются из строки плана: при `is_subgrouped = true` лабораторные/практические часы (`labs`) удваиваются, итог = базовая нагрузка + `labs` (например, 30 ч. → 60 ч.); при `is_subgrouped = false` итог не меняется. В `total_quantity_hours` при создании сохраняется рассчитанное значение, а `GET /api/workloads` и `GET /api/teacher/{id}/disciplines` возвращают актуальный расчёт и маркер «по подгруппам».
- `teacher_specialization` — допуск преподавателя к специальностям; ограничивает выбор преподавателя для групп других специальностей. Явное закрепление дисциплины за преподавателем в `workload` важнее этого допуска.

### 2.8. Нагрузка по видам занятий и подгруппам M14

- Схема `workload` не менялась: задействованы существующие колонки `type_lessons` (ссылка на справочник `type_lessons`), `subgroup` и `total_quantity_hours`. Миграция `SeedWorkloadLessonTypes` идемпотентно добавляет в `type_lessons` строки `1 — Теория` и `2 — Практика` (`ON CONFLICT DO NOTHING`) и выставляет последовательность.
- `workload.type_lessons = 1` — теория для всей группы (`subgroup IS NULL`); `2` — практика: `subgroup IS NULL` для дисциплины без подгрупп или `subgroup = id_subgroup` для практики конкретной подгруппы. Старые строки с `type_lessons IS NULL` работают как прежде — дисциплина целиком.
- Для типизированной строки `total_quantity_hours` хранит часы именно этой строки: например, при `Theory = 20`, `Labs = 30`, `is_subgrouped = true` создаются три строки — теория 20 ч (вся группа), практика 30 ч (подгруппа 1) и практика 30 ч (подгруппа 2), суммарно 80 ч. API проверяет накопительный лимит в рамках группы по виду занятия и подгруппе и отклоняет перерасход `400`.
- `GET /api/lookups/teachers` с `subgroupId`/`lessonType` отбирает преподавателей по точному совпадению типизированной строки нагрузки; если закрепления нет, возвращается пустой список, а редактор расписания показывает сообщение «Преподаватель не закреплён в нагрузке…». При сохранении урока проверяется соответствие подгруппы/всей группы типу строки преподавателя.
- `schedule_entry` по-прежнему не хранит вид занятия: конфликты и параллельные уроки подгрупп определяются по `subgroup` (урок всей группы конфликтует с любой подгруппой, разные подгруппы в одном слоте допустимы при разных преподавателях и аудиториях).

### 2.9. Нагрузка по семестрам M15

- Задействована существующая колонка `workload.semester` (nullable integer): теперь она хранит номер семестра `1`–`12` (`Workload.SemesterNumber`), а `NULL` — унаследованную привязку «на все семестры». Миграция `AddWorkloadSemesterNumber` удаляет устаревший FK `workload_semester_fkey` на пустую таблицу `semester(id_semester)`: номера семестров согласованы с `schedule_entry.semester_number` и `curriculum_semester_load.semester_number`, а не ссылаются на строки `semester`.
- Схема таблицы и лимиты не меняются: `total_quantity_hours` по-прежнему хранит часы строки, а накопительный лимит плана считается по дисциплине, плану, группе, виду занятия и подгруппе суммарно по всем семестрам. Семестр входит только в уникальность закрепления (повтор с точным равенством семестра, `NULL` совпадает только с `NULL`), в фильтр lookup преподавателей и в проверку урока.
- `GET /api/lookups/teachers?semester=N` оставляет строки с `semester = N` и унаследованные `semester IS NULL`; строки, закреплённые только за другими семестрами, отбрасываются. `GET /api/lookups/teachers` дополнительно ограничивает типизированные строки группой (`group_ = groupId OR group_ IS NULL`).
- При проверке урока преподаватель должен иметь типизированную строку нужного вида/подгруппы в семестре урока или унаследованную строку без семестра; иначе возвращается `400` с указанием семестра и группы. Автогенерация расписания также учитывает семестр и группу при выборе преподавателей.

### 2.10. Практика и экзамен M16

- Таблица `schedule_special_entry` хранит особые события расписания: `id_special_entry`, `date_`, `day_of_week` (ISO 1–7), `lesson` (FK на `lessons`), `group_` (FK на `group_`), `kind` (`Practice`/`Exam`), `practice_type` (`UP`/`PP`/`PPD`, для экзамена `NULL`), `cabinet` (FK на `cabinet`, только для экзамена), `discipline` (nullable FK на `discipline`, только для экзамена), `teacher` (nullable FK на `users`, преподаватель экзамена), `semester_number` (1–12), `created_at`.
- Буква события определяется по `kind` и номеру урока (`ScheduleSpecialRules`: «ПРАКТИКА» на уроках 1–8, «ЭКЗАМЕН» на уроках 1–7), поэтому занятые уроки группы можно пропускать без сдвига букв. У экзамена занятость выбранной аудитории на других уроках не учитывается — свободные у группы уроки 1–7 заполняются все.
- Уникальный индекс `ux_schedule_special_group_slot` по `(date_, lesson, group_)` не даёт разместить два события в одном слоте группы (независимо от семестра). Индекс `idx_schedule_special_cabinet_slot` по `(date_, lesson, cabinet)` ускоряет выборки по аудитории; `idx_schedule_special_teacher_date` и `IX_schedule_special_entry_teacher` — по преподавателю экзамена.
- При размещении и при создании/изменении обычного урока проверяются и обычные, и особые записи: событие занимает слот группы и аудиторию экзамена. Конфликты возвращаются в том же формате `409`, что и накладки обычных уроков. Генератор черновика также считает слоты особых событий занятыми.
- Особые события объединяются с обычными уроками в ответах расписания группы, корпуса и преподавателя; в DTO они помечены `IsSpecial`, содержат `Letter`, `SpecialLabel`, вид практики/аудиторию экзамена, а для экзамена — `DisciplineId`/`Discipline`, `TeacherId`/`Teacher`, `AssistantIds`/`Assistants`.
- Старые строки `schedule_special_entry` с `discipline = NULL` и `teacher = NULL` (созданные до M18) допустимы.
- Схема БД для привязки событий к учебному плану не меняется: допустимые практики и экзамены выводятся из `curriculum_item.code` (`УП*`/`ПП*`/`ПДП*` после нормализации) и `curriculum_semester_load` (`hours > 0`, `is_exam = true`) по плану группы в нужном семестре и проверяются API при каждом размещении. Событие — это набор строк `schedule_special_entry` (по одной на урок); редактирование по `entryId` и удаление события выполняются над всеми строками события (ключ: `date_`, `group_`, `kind`, для практики ещё `practice_type`): старые строки удаляются, новые вставляются в транзакции (сначала удаление, затем вставка), не затрагивая другие события дня.

### 2.11. «Разговоры о важном» и классные руководители M17

- `discipline.is_rv` (boolean, default `false`) — признак системной дисциплины «Разговоры о важном» (`Discipline.IsRv`). Миграция `AddRvAndClassTeachers` идемпотентно добавляет дисциплину «Разговоры о важном» с `is_rv = true`, а `DatabaseBootstrapper` гарантирует её наличие при запуске. Дисциплина не входит в `curriculum_item`, `workload` и не имеет плановых часов; API запрещает её удаление и переименование.
- `class_teacher` — закрепление классного руководителя за группой: `id_class_teacher`, `group_` (FK на `group_`, `ON DELETE CASCADE`), `teacher` (FK на `users`, `ON DELETE CASCADE`). Уникальный индекс `ux_class_teacher_group` по `group_` разрешает не более одного классного руководителя на группу; индекс `idx_class_teacher_teacher` ускоряет выборку по преподавателю.
- Классный руководитель — единственный, кто может вести «Разговоры о важном» у своей группы. Часы РВ не хранятся в БД: они вычисляются по `schedule_entry` (количество уроков РВ × 1 академический час) для кабинета преподавателя и остатка часов.
- Группы переводятся на следующий курс автоматически при старте API (`GroupProgressionService`): курс определяется по `group_.year_admission` и началу учебного года (1 сентября), при отставании меняются `group_.course` и первая цифра `group_.number_group` (`102 → 202 → 302 → 402`). Операция идемпотентна, выпустившиеся группы (курс > 4) не меняются.

### 2.12. Преподаватель и ассистенты экзамена, замены M18

- `schedule_special_entry.discipline` — nullable FK на `discipline` (`ON DELETE RESTRICT`), `schedule_special_entry.teacher` — nullable FK на `users` (`ON DELETE RESTRICT`): заполняются только для экзамена; для практики и старых строк равны `NULL`. Индексы `IX_schedule_special_entry_discipline`, `IX_schedule_special_entry_teacher` и `idx_schedule_special_teacher_date (date_, teacher)` ускоряют проверки и выборку расписания преподавателя.
- `schedule_special_assistant` — ассистенты экзамена: `id_special_assistant` (PK), `special_entry` (FK на `schedule_special_entry`, `ON DELETE CASCADE`), `teacher` (FK на `users`, `ON DELETE RESTRICT`). Уникальный индекс `ux_schedule_special_assistant_entry_teacher` по `(special_entry, teacher)` не даёт дублировать ассистента в одном событии; индекс `idx_schedule_special_assistant_teacher` ускоряет выборку по преподавателю. Запись создаётся для каждой строки экзамена (каждого урока 1–7), поэтому преподаватель/ассистент видит экзамен во всех его слотах.
- `schedule_entry.replacement_teacher` — nullable FK на `users` (`ON DELETE RESTRICT`, индекс `IX_schedule_entry_replacement_teacher`), заменяющий преподаватель урока. `teacher` при этом остаётся основным преподавателем; при смене/удалении урока замена сбрасывается, при `PUT /api/schedule/{id}` — очищается.
- Семантика занятости: в `ScheduleConflictChecker` основной преподаватель считается занятым в слоте только при `replacement_teacher IS NULL`, а заменяющий (`replacement_teacher = teacherId`) — занятым. Генератор черновика аналогично считает заменяющего занятым, а основного свободным, и добавляет синтетическую занятость преподавателя и ассистентов экзамена на все уроки дня экзамена.
- Преподавателю и ассистентам экзамена запрещены обычные уроки (как основные, так и замены) и участие в другом экзамене в день экзамена; это проверяется в приложении при создании/изменении урока, сохранении черновика, размещении экзамена и назначении замены.
- Замены не используют унаследованную таблицу `replacement`: она остаётся зарезервированной под версионность переносов. Кабинет преподавателя (`GET /api/teacher/{id}/disciplines`) собирает раздел `replacements` из `schedule_entry` с `replacement_teacher = teacherId` и добавляет по 1 часу (`AcademicHoursPerLesson`) к итоговым часам дисциплины.

## 3. Целевая схема

Целевая модель описана в исходной схеме проекта и включает следующие группы таблиц.

### 3.1. Справочники

| Таблица | Назначение |
|---|---|
| `roles` | Роли пользователей |
| `status_user` | Статусы пользователей |
| `status_version` | Статусы версий расписания |
| `discipline` | Дисциплины |
| `specialization` | Специальности и профессии |
| `corpus` | Корпуса |
| `course` | Курсы |
| `type_fastening` | Тип закрепления нагрузки (приказ, ГПХ) |
| `lessons` | Номера и время пар |
| `type_lessons` | Тип занятия (теория, практика) |
| `academic_year` | Учебные годы |
| `semester` | Семестры |
| `group_` | Учебные группы |
| `subgroup` | Подгруппы учебных групп (M4) |
| `type_cabinet` | Типы аудиторий |
| `cabinet` | Аудитории, кабинеты, лаборатории |

### 3.2. Пользователи и доступ

| Таблица | Назначение |
|---|---|
| `users` | Учётные записи |
| `user_session` | Refresh-сессии |
| `user_student` | Связь студента с группой |

### 3.3. Учебный процесс

| Таблица | Назначение |
|---|---|
| `curriculum` | Учебный план: заголовок (M3), строки `curriculum_item`, часы `semester_load` |
| `workload` | Нагрузка преподавателя |
| `class_teacher` | Классный руководитель группы (M17) |
| `schedule_version` | Версии расписания |
| `schedule` | Занятия расписания (целевая таблица; M2 использует `schedule_entry`) |
| `replacement` | Замены и переносы |
| `status_note` | Статусы уведомлений |
| `note` | Уведомления |

> Фактическая реализация M2 хранит недельную сетку в `schedule_entry`, а не в `schedule`. Таблицы `schedule`, `schedule_version`, `workload` и `replacement` пока не используются и зарезервированы под версионность и переносы; замены преподавателей M18 хранятся в `schedule_entry.replacement_teacher` и `schedule_special_assistant`. Учебный план реализован в нормализованном виде: `curriculum` → `curriculum_item` → `semester_load`.

### 3.4. Целевые индексы

```sql
CREATE INDEX idx_schedule_workload ON schedule(workload);
CREATE INDEX idx_schedule_version ON schedule(schedule_version);
CREATE INDEX idx_schedule_group_date ON schedule(group_, date_);
CREATE INDEX idx_schedule_cabinet ON schedule(cabinet);
CREATE INDEX idx_schedule_date ON schedule(date_);

CREATE INDEX idx_workload_users ON workload(users);
CREATE INDEX idx_workload_group ON workload(group_);
CREATE INDEX idx_workload_semester ON workload(semester);

CREATE INDEX idx_replacement_schedule ON replacement(schedule);
CREATE INDEX idx_note_recipient_status ON note(recipient, status_note);
```

## 4. Ключевые связи целевой модели

```text
academic_year 1 ── N semester
semester      1 ── N workload
semester      1 ── N schedule_version

specialization 1 ── N group_ 1 ── N subgroup
corpus         1 ── N group_
corpus         1 ── N cabinet

curriculum 1 ── N workload
users      1 ── N workload
group_     1 ── N workload
subgroup   1 ── N workload

workload         1 ── N schedule
schedule_version 1 ── N schedule
cabinet          1 ── N schedule
lessons          1 ── N schedule

schedule 1 ── N replacement
users    1 ── N note (sender / recipient)
```

## 5. Правила и ограничения

### 5.1. Жёсткие ограничения (Hard Constraints)

Система обязана не допускать:

1. преподавателя на двух парах одновременно;
2. группу на двух парах одновременно;
3. аудиторию на двух парах одновременно;
4. аудиторию вместимостью меньше числа студентов группы;
5. аудиторию без необходимого оборудования для дисциплины;
6. физически невозможный переход между корпусами (целевое требование).

### 5.2. Мягкие критерии (Soft Constraints)

- минимизация «окон» у преподавателей и студентов;
- равномерность нагрузки по дням недели;
- учёт пожеланий преподавателей;
- минимизация перемещений между корпусами.

## 6. Refresh-сессии

- В `user_session.refresh_token_hash` хранится SHA-256 хэш refresh-токена в hex-формате (64 символа). Сам токен в БД не попадает.
- `expires_at` — срок действия сессии: 30 дней при `remember_me = true`, иначе 8 часов.
- При `/api/auth/refresh` старая сессия помечается `revoked = true`, заполняются `revoked_at` и `replaced_by_token_hash`, создаётся новая строка.
- При `/api/auth/logout` текущая сессия отзывается.
- Уникальный индекс по `refresh_token_hash` исключает коллизии; индекс по `user_id` ускоряет выборку сессий пользователя.
- Даты в PostgreSQL хранятся как `timestamp without time zone`; EF-конвертер приводит UTC `DateTime` к `timestamp without time zone` при записи и обратно к UTC при чтении.

## 7. Известные ограничения

- Реализована только недельная сетка M2 (`schedule_entry`); версии, публикация, замены и уведомления пока отсутствуют.
- Накладки преподавателя и аудитории проверяются в коде, а не ограничениями БД. Уникальный индекс гарантирует только отсутствие двух пар у группы в одном слоте семестра.
- Учебный план связан с расписанием по специальности, году набора и семестру; распределение часов между преподавателями (`workload`) пока не реализовано.
- Коэффициент «1 урок = 1 академический час» пока фиксирован в коде и не настраивается через звонки.
- Генератор не хранит отдельную сущность черновика: предпросмотр существует только в памяти, а сохранение сразу создаёт обычные уроки. Версии расписания появятся позже.
- Не все внешние ключи и уникальные ограничения целевой схемы реализованы.
- `login` в EF-модели не помечен как уникальный (в SQL-скрипте и миграции уникальность добавлена).
- `Group.YearAdmission` хранится как `timestamp`, в целевой схеме — `date`.
- Нет seed-данных для справочников; демо-пользователи создаются отдельным dev-скриптом.

## 8. Работа с миграциями

```bash
# Применить миграции
dotnet ef database update \
  --project ARK_Infrastructure \
  --startup-project API_ARK

# Создать новую миграцию
dotnet ef migrations add <Name> \
  --project ARK_Infrastructure \
  --startup-project API_ARK

# Откатить последнюю миграцию
dotnet ef database update <PreviousMigration> \
  --project ARK_Infrastructure \
  --startup-project API_ARK
```
