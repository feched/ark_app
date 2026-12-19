using System;
using System.Collections.Generic;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Нагрузка преподавателя: закрепление дисциплины (строки учебного плана)
    /// за конкретным пользователем-преподавателем. Используется, чтобы в
    /// редакторе расписания предлагать только тех преподавателей, которые
    /// действительно ведут выбранную дисциплину.
    /// </summary>
    public class Workload
    {
        public int Id { get; set; }

        public int? TeacherId { get; set; }
        public User? Teacher { get; set; }

        public int? DisciplineId { get; set; }
        public Discipline? Discipline { get; set; }

        /// <summary>Учебный план, в котором находится дисциплина.</summary>
        public int? CurriculumId { get; set; }
        public Curriculum? Curriculum { get; set; }

        public int? GroupId { get; set; }
        public Group? Group { get; set; }

        public int? SubgroupId { get; set; }
        public Subgroup? Subgroup { get; set; }

        /// <summary>Идентификаторы справочников исходной БД (необязательные).</summary>
        public int? TypeFasteningId { get; set; }
        public int? TypeLessonsId { get; set; }

        /// <summary>
        /// Номер семестра (1–12), в котором преподаватель ведёт дисциплину.
        /// NULL — старая нагрузка без привязки к семестру (действует на все).
        /// </summary>
        public int? SemesterNumber { get; set; }

        public int? TotalQuantityHours { get; set; }
    }
}
