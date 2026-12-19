using System;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Особое событие расписания группы на конкретном уроке: буква практики
    /// (ПРАКТИКА) или экзамена (ЭКЗАМЕН). Не имеет преподавателя и дисциплины,
    /// поэтому хранится отдельно от <see cref="ScheduleEntry"/> и занимает слот
    /// группы (а экзамен — ещё и аудиторию).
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

        /// <summary>Номер семестра (1–12), к которому относится событие.</summary>
        public int SemesterNumber { get; set; } = 1;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
