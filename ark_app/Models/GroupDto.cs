using System;
using System.Collections.Generic;
using System.Text;

namespace ark_app.Models
{
    public class GroupDto
    {
        public int Id { get; set; }
        public string NumberGroup { get; set; } = string.Empty;
        public int CorpusId { get; set; }
        public int CourseId { get; set; }
        public string CourseName { get; set; } = string.Empty;
        public string SpecializationName { get; set; } = string.Empty;
    }
}
