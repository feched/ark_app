using System;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Особое событие расписания группы на конкретном уроке: буква практики
    /// (ПРАКТИКА) или экзамена (ЭКЗАМЕН). Хранится отдельно от
    /// <see cref="ScheduleEntry"/> и занимает слот группы (а экзамен — ещё и
    /// аудиторию). Для экзамена дополнительно указываются дисциплина,
    /// преподаватель и ассистенты.
    /// </summary>
    public class ScheduleSpecialEntry
    {
        public int Id { get; set; }

        public DateOnly Date { get; set; }

        /// <summary>День недели по ISO: 1 — понедельник, 7 — воскресенье.</summary>
        public int DayOfWeek { get; set; }

        public int LessonId { get; set; }
        public Lesson? Lesson { get; set; }

        public int GroupId { get; set; }
        public Group? Group { get; set; }

        /// <summary>Вид события: <c>Practice</c> или <c>Exam</c>.</summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>Вид практики: <c>UP</c>, <c>PP</c> или <c>PPD</c>; для экзамена — <c>null</c>.</summary>
        public string? PracticeType { get; set; }

        /// <summary>Аудитория экзамена; для практики — <c>null</c>.</summary>
        public int? CabinetId { get; set; }
        public Cabinet? Cabinet { get; set; }

        /// <summary>Дисциплина (предмет) экзамена; для практики — <c>null</c>.</summary>
        public int? DisciplineId { get; set; }
        public Discipline? Discipline { get; set; }

        /// <summary>Преподаватель экзамена; для практики — <c>null</c>.</summary>
        public int? TeacherId { get; set; }
        public User? Teacher { get; set; }

        /// <summary>Ассистенты преподавателя экзамена.</summary>
        public ICollection<ScheduleSpecialAssistant> Assistants { get; set; } =
            new List<ScheduleSpecialAssistant>();

        /// <summary>Номер семестра (1–12), к которому относится событие.</summary>
        public int SemesterNumber { get; set; } = 1;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
