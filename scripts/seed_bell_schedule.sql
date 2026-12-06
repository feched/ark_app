-- ============================================================
-- АИС «Электронное расписание колледжа» (EduCore)
-- Звонки (время уроков) для каждого корпуса.
--
-- Время взято из «Расписания уроков» колледжа. Обеды в таблицу
-- не добавляются: перемена — это разрыв между time_end и
-- time_start следующего урока.
--
-- Скрипт идемпотентен: повторный запуск обновляет время.
-- Применение:
--   psql -U postgres -d ark_db -f scripts/seed_bell_schedule.sql
-- ============================================================

WITH bell(number_lessons, time_start, time_end) AS (
    VALUES
        ('1', '09:00'::time, '09:45'::time),
        ('2', '09:50'::time, '10:35'::time),
        ('3', '10:50'::time, '11:35'::time),
        ('4', '11:55'::time, '12:40'::time),
        ('5', '13:00'::time, '13:45'::time),
        ('6', '13:50'::time, '14:35'::time),
        ('7', '14:40'::time, '15:25'::time),
        ('8', '15:30'::time, '16:15'::time)
)
INSERT INTO lessons (number_lessons, time_start, time_end, corpus)
SELECT bell.number_lessons, bell.time_start, bell.time_end, corpus.id_corpus
FROM corpus
CROSS JOIN bell
ON CONFLICT (corpus, number_lessons) DO UPDATE
SET time_start = EXCLUDED.time_start,
    time_end   = EXCLUDED.time_end;
