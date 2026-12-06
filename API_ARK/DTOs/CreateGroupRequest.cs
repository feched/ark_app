namespace API_ARK.DTOs
{
    public class CreateGroupRequest
    {
        public string NumberGroup { get; set; } = string.Empty;
        public int CorpusId { get; set; }
        public int SpecializationId { get; set; }
        public int CourseId { get; set; }
        public DateTime? YearAdmission { get; set; }
    }
}
