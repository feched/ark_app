using System.Text.Json.Serialization;

namespace API_ARK.DTOs
{
    /// <summary>Группа с закреплённым классным руководителем (M17).</summary>
    public class ClassTeacherDto
    {
        public int GroupId { get; set; }
        public string NumberGroup { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public string SpecializationName { get; set; } = string.Empty;
        public int? TeacherId { get; set; }
        public string? TeacherName { get; set; }

        [JsonIgnore]
        public bool HasTeacher => TeacherId.HasValue;
    }

    /// <summary>Назначение классного руководителя группе.</summary>
    public class ClassTeacherRequest
    {
        public int TeacherId { get; set; }
    }
}
