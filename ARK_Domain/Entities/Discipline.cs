using System;
using System.Collections.Generic;
using System.Text;

namespace ARK_Domain.Entities
{
    public class Discipline
    {
        public int Id { get; set; }
        public string NameDiscipline { get; set; } = string.Empty;

        /// <summary>
        /// Признак дисциплины «Разговоры о важном» (M17). Такая дисциплина
        /// не входит в учебные планы и не имеет фиксированной нагрузки:
        /// её ведут классные руководители групп, а часы считаются по
        /// фактически поставленным урокам.
        /// </summary>
        public bool IsRv { get; set; }
    }
}
