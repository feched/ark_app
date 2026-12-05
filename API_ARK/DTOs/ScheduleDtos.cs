namespace API_ARK.DTOs
{
    public class ScheduleLessonDto
    {
        public int Id { get; set; }
        public int Number { get; set; }
        public string TimeStart { get; set; } = string.Empty;
        public string TimeEnd { get; set; } = string.Empty;
    }

    public class ScheduleEntryDto
    {
        public int Id { get; set; }
        public int DayOfWeek { get; set; }
        public int LessonId { get; set; }
        public int LessonNumber { get; set; }
        public string TimeStart { get; set; } = string.Empty;
        public string TimeEnd { get; set; } = string.Empty;
        public int DisciplineId { get; set; }
        public string Discipline { get; set; } = string.Empty;
        public int TeacherId { get; set; }
        public string Teacher { get; set; } = string.Empty;
        public int CabinetId { get; set; }
        public string Cabinet { get; set; } = string.Empty;
        public int GroupId { get; set; }
        public string GroupNumber { get; set; } = string.Empty;
        public string CorpusName { get; set; } = string.Empty;
        public bool IsReplacement { get; set; }
    }

    public class ScheduleDayDto
    {
        public int DayOfWeek { get; set; }
        public string Date { get; set; } = string.Empty;
        public List<ScheduleEntryDto> Entries { get; set; } = new();
    }

    public class GroupScheduleDto
    {
        public int GroupId { get; set; }
        public string GroupNumber { get; set; } = string.Empty;
        public int CorpusId { get; set; }
        public string WeekStart { get; set; } = string.Empty;
        public List<ScheduleLessonDto> Lessons { get; set; } = new();
        public List<ScheduleDayDto> Days { get; set; } = new();
    }

    public class TeacherScheduleDto
    {
        public int TeacherId { get; set; }
        public string TeacherName { get; set; } = string.Empty;
        public string WeekStart { get; set; } = string.Empty;
        public List<ScheduleLessonDto> Lessons { get; set; } = new();
        public List<ScheduleDayDto> Days { get; set; } = new();
    }

    public class CorpusScheduleGroupDto
    {
        public int GroupId { get; set; }
        public string NumberGroup { get; set; } = string.Empty;
        public string CourseName { get; set; } = string.Empty;
        public List<ScheduleEntryDto> Entries { get; set; } = new();
    }

    public class CorpusScheduleDto
    {
        public int CorpusId { get; set; }
        public string CorpusName { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
        public int DayOfWeek { get; set; }
        public List<ScheduleLessonDto> Lessons { get; set; } = new();
        public List<CorpusScheduleGroupDto> Groups { get; set; } = new();
    }

    public class ScheduleEntryRequest
    {
        public int DayOfWeek { get; set; }
        public int LessonId { get; set; }
        public int GroupId { get; set; }
        public int TeacherId { get; set; }
        public int CabinetId { get; set; }
        public int DisciplineId { get; set; }
    }

    public class ScheduleConflictDto
    {
        public string Type { get; set; } = string.Empty;
        public int EntryId { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class ScheduleConflictResponse
    {
        public string Message { get; set; } = "Конфликт расписания";
        public List<ScheduleConflictDto> Conflicts { get; set; } = new();
    }
}
