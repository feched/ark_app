using System;
using System.Collections.Generic;
using System.Text;

namespace ARK_Domain.Entities
{
    public class Specialization
    {
        public int Id { get; set; }
        public string CodeSpecialization { get; set; } = string.Empty;
        public string NameSpecialization { get; set; } = string.Empty;

        /// <summary>Короткое обозначение для группы, например «РУПО».</summary>
        public string ShortName { get; set; } = string.Empty;
    }
}
