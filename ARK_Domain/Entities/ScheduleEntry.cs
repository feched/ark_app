using System;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Конкретный урок в расписании на календарную дату: дата, номер урока,
    /// группа, преподаватель, аудитория и дисциплина.
    /// </summary>
    public class ScheduleEntry
    {
        public int Id { get; set; }

        /// <summary>
        /// Календарная дата урока. Именно она определяет, в какой день
        /// показывается занятие; урок не повторяется каждую неделю.
        /// </summary>
        public DateOnly Date { get; set; }

        /// <summary>День недели по ISO: 1 — понедельник, 7 — воскресенье.</summary>
        public int DayOfWeek { get; set; }

        public int LessonId { get; set; }
        public Lesson? Lesson { get; set; }

        public int GroupId { get; set; }
        public Group? Group { get; set; }

        /// <summary>
        /// Подгруппа, для которой идёт урок. <c>null</c> — занятие для всей
        /// группы. Параллельные уроки разных подгрупп в одном слоте допустимы.
        /// </summary>
        public int? SubgroupId { get; set; }
        public Subgroup? Subgroup { get; set; }

        public int TeacherId { get; set; }
        public User? Teacher { get; set; }

        /// <summary>
        /// Заменяющий преподаватель (M18). <c>null</c> — урок ведёт
        /// основной преподаватель <see cref="TeacherId"/>.
        /// </summary>
        public int? ReplacementTeacherId { get; set; }
        public User? ReplacementTeacher { get; set; }

        public int CabinetId { get; set; }
        public Cabinet? Cabinet { get; set; }

        public int DisciplineId { get; set; }
        public Discipline? Discipline { get; set; }

        /// <summary>Номер семестра, к которому относится урок (1–12).</summary>
        public int SemesterNumber { get; set; } = 1;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
    }
}
