using System;
using System.Collections.Generic;
using System.Text;

namespace ark_app.Models
{
    public class GroupDto
    {
        public int Id { get; set; }
        public string NumberGroup { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public string SpecializationName { get; set; } = string.Empty;
    }
}
