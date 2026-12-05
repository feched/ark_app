using System;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Звонок (номер и время урока) для конкретного корпуса.
    /// Позволяет разным корпусам иметь собственное расписание звонков.
    /// </summary>
    public class Lesson
    {
        public int Id { get; set; }

        /// <summary>Номер урока в виде строки — так он хранится в исходной БД.</summary>
        public string NumberLesson { get; set; } = string.Empty;

        public TimeOnly TimeStart { get; set; }
        public TimeOnly TimeEnd { get; set; }

        public int CorpusId { get; set; }
        public Corpus? Corpus { get; set; }
    }
}
