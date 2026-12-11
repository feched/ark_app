using System;
using System.Collections.Generic;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Учебный план специальности на определённый год набора.
    /// Строки плана (дисциплины) хранятся в <see cref="CurriculumItem"/>,
    /// а часы по семестрам — в <see cref="SemesterLoad"/>.
    /// </summary>
    public class Curriculum
    {
        public int Id { get; set; }

        public int SpecializationId { get; set; }
        public Specialization? Specialization { get; set; }

        /// <summary>Год набора, например 2026.</summary>
        public int Year { get; set; }

        /// <summary>Необязательное название плана для отображения.</summary>
        public string? Name { get; set; }

        /// <summary>
        /// Итоговая нагрузка плана по данным Excel (с учётом промежуточной
        /// и государственной аттестации). Если не задана, итог считается
        /// по строкам плана.
        /// </summary>
        public int? TotalLoad { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<CurriculumItem> Items { get; set; } = new List<CurriculumItem>();
    }
}
