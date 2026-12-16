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

        /// <summary>
        /// Дисциплина делится на подгруппы: в расписании допускаются
        /// параллельные занятия для подгрупп 1 и 2.
        /// </summary>
        public bool IsSplitIntoSubgroups { get; set; }

        /// <summary>Общая нагрузка по строке плана (колонка F в Excel).</summary>
        public int TotalLoad { get; set; }

        /// <summary>Самостоятельная учебная работа (колонка G).</summary>
        public int IndependentWork { get; set; }

        /// <summary>Нагрузка во взаимодействии с преподавателем (колонка H).</summary>
        public int TotalClasses { get; set; }

        /// <summary>Теоретическое обучение (колонка I).</summary>
        public int Theory { get; set; }

        /// <summary>Лабораторные и практические занятия (колонка J).</summary>
        public int Labs { get; set; }

        /// <summary>Курсовые работы и проекты (колонка K).</summary>
        public int Coursework { get; set; }

        /// <summary>Учебная и производственная практики (колонка L).</summary>
        public int Practice { get; set; }

        /// <summary>Консультации (колонка M).</summary>
        public int Consultations { get; set; }

        /// <summary>Промежуточная аттестация (колонка N).</summary>
        public int Attestation { get; set; }

        public ICollection<SemesterLoad> SemesterLoads { get; set; } = new List<SemesterLoad>();
    }
}
