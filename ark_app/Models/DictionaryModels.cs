using System;
using System.Collections.Generic;
using System.Text;

namespace ark_app.Models
{
    public class CabinetDto
    {
        public int Id { get; set; }
        public string NumCab { get; set; } = string.Empty;
        public int? CorpusId { get; set; }
        public string CorpusName { get; set; } = string.Empty;
        public int? TypeCabinetId { get; set; }
        public string TypeName { get; set; } = string.Empty;
    }

    public class DisciplineDto
    {
        public int Id { get; set; }
        public string NameDiscipline { get; set; } = string.Empty;

        /// <summary>Дисциплина делится на подгруппы.</summary>
        public bool IsSplitIntoSubgroups { get; set; }

        /// <summary>Сколько строк учебных планов ссылается на дисциплину.</summary>
        public int CurriculumCount { get; set; }

        public bool IsLinkedToCurriculum => CurriculumCount > 0;

        public string CurriculumLabel => IsLinkedToCurriculum
            ? $"Привязана к учебному плану ({CurriculumCount})"
            : "—";

        public string SplitLabel => IsSplitIntoSubgroups ? "Делится на подгруппы" : string.Empty;
    }

}
