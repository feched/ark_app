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

        /// <summary>Индекс дисциплины из учебного плана (например, МДК.02.02).</summary>
        public string? Code { get; set; }

        /// <summary>Дисциплина делится на подгруппы.</summary>
        public bool IsSubgrouped { get; set; }

        /// <summary>Системная дисциплина «Разговоры о важном» (M17).</summary>
        public bool IsRv { get; set; }

        /// <summary>Сколько строк учебных планов ссылается на дисциплину.</summary>
        public int CurriculumCount { get; set; }

        public bool IsLinkedToCurriculum => CurriculumCount > 0;

        public string CurriculumLabel => IsLinkedToCurriculum
            ? $"Привязана к учебному плану ({CurriculumCount})"
            : "—";

        /// <summary>Индекс и название одной строкой для подсказок поиска.</summary>
        public string SearchLabel => string.IsNullOrWhiteSpace(Code)
            ? NameDiscipline
            : $"{Code} — {NameDiscipline}";

        public string SplitLabel => IsSubgrouped ? "Делится на подгруппы" : string.Empty;
    }

}
