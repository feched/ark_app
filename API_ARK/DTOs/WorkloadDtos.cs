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
}
