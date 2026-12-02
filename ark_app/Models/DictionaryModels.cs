using System;
using System.Collections.Generic;
using System.Text;

namespace ark_app.Models
{
    public class CabinetDto
    {
        public int Id { get; set; }
        public string NumCab { get; set; } = string.Empty;
        public string CorpusName { get; set; } = string.Empty;
        public string TypeName { get; set; } = string.Empty;
    }

    public class DisciplineDto
    {
        public int Id { get; set; }
        public string NameDiscipline { get; set; } = string.Empty;
    }

}
