using System;
using System.Collections.Generic;
using System.Text;

namespace ARK_Domain.Entities
{
    public class Group
    {
        public int Id { get; set; }
        
        public int CorpusId { get; set; }
        public Corpus? Corpus { get; set; }

        public int SpecializationId { get; set; }
        public Specialization? Specialization { get; set; }

        public int CourseId { get; set; }
        public Course? Course { get; set; }

        public string NumberGroup { get; set; } = string.Empty;
        public DateTime YearAdmission { get; set; }
    }
}
