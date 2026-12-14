namespace API_ARK.DTOs
{
    /// <summary>Закрепление дисциплины за преподавателем (нагрузка).</summary>
    public class WorkloadDto
    {
        public int Id { get; set; }
        public int? TeacherId { get; set; }
        public string TeacherName { get; set; } = string.Empty;
        public int? DisciplineId { get; set; }
        public string DisciplineName { get; set; } = string.Empty;
        public int? CurriculumId { get; set; }
        public string CurriculumName { get; set; } = string.Empty;
        public int? GroupId { get; set; }
        public string GroupName { get; set; } = string.Empty;
        public int? TotalQuantityHours { get; set; }
    }

    /// <summary>Запрос на закрепление дисциплины за преподавателем.</summary>
    public class WorkloadRequest
    {
        public int TeacherId { get; set; }
        public int DisciplineId { get; set; }

        /// <summary>Учебный план, из которого выбрана дисциплина.</summary>
        public int? CurriculumId { get; set; }

        public int? GroupId { get; set; }
        public int? TotalQuantityHours { get; set; }
    }

    /// <summary>Закрепление специальности за преподавателем.</summary>
    public class TeacherSpecializationDto
    {
        public int Id { get; set; }
        public int TeacherId { get; set; }
        public string TeacherName { get; set; } = string.Empty;
        public int SpecializationId { get; set; }
        public string CodeSpecialization { get; set; } = string.Empty;
        public string NameSpecialization { get; set; } = string.Empty;
        public string DisplayName => $"{CodeSpecialization} — {NameSpecialization}";
    }

    /// <summary>Запрос на закрепление специальности за преподавателем.</summary>
    public class TeacherSpecializationRequest
    {
        public int TeacherId { get; set; }
        public int SpecializationId { get; set; }
    }
}
