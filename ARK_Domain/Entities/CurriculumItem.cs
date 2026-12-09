using System.Collections.Generic;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Дисциплина в учебном плане: порядковый номер строки и ссылка
    /// на справочник дисциплин.
    /// </summary>
    public class CurriculumItem
    {
        public int Id { get; set; }

        public int CurriculumId { get; set; }
        public Curriculum? Curriculum { get; set; }

        public int DisciplineId { get; set; }
        public Discipline? Discipline { get; set; }

        /// <summary>Порядковый номер строки в плане (1, 2, 3, ...).</summary>
        public int Index { get; set; }

        /// <summary>
        /// Индекс дисциплины из учебного плана (например, ОУД.01, СГ.02, МДК.01.01).
        /// Заполняется при импорте из Excel; для строк, добавленных вручную, может быть пустым.
        /// </summary>
        public string? Code { get; set; }

        public ICollection<SemesterLoad> SemesterLoads { get; set; } = new List<SemesterLoad>();
    }
}
