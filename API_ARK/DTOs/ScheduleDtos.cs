using System.Text.Json.Serialization;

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
        public string Date { get; set; } = string.Empty;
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
        public int? SubgroupId { get; set; }
        public string SubgroupNumber { get; set; } = string.Empty;
        public string CorpusName { get; set; } = string.Empty;
        public int SemesterNumber { get; set; }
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
        public string TeacherFullName { get; set; } = string.Empty;

        /// <summary>Дисциплины преподавателя в выбранном семестре.</summary>
        public List<string> Disciplines { get; set; } = new();

        public int SemesterNumber { get; set; }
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
        /// <summary>Календарная дата урока. Сервер сохраняет именно её.</summary>
        public DateOnly Date { get; set; }

        public int DayOfWeek { get; set; }
        public int LessonId { get; set; }
        public int GroupId { get; set; }
        public int? SubgroupId { get; set; }
        public int TeacherId { get; set; }
        public int CabinetId { get; set; }
        public int DisciplineId { get; set; }
        public int SemesterNumber { get; set; } = 1;
    }

    /// <summary>Остаток часов по дисциплине учебного плана.</summary>
    public class RemainingHoursDto
    {
        public int GroupId { get; set; }
        public int DisciplineId { get; set; }
        public int SemesterNumber { get; set; }
        public bool HasPlan { get; set; }

        [JsonPropertyName("planned")]
        public int PlannedHours { get; set; }

        [JsonPropertyName("scheduled")]
        public int ScheduledHours { get; set; }

        [JsonPropertyName("remaining")]
        public int RemainingHours { get; set; }

        public int LessonsScheduled { get; set; }
        public int LessonsRemaining { get; set; }
        public int HoursPerLesson { get; set; }

        /// <summary>Дисциплина в плане делится на подгруппы.</summary>
        public bool IsSplitIntoSubgroups { get; set; }
    }

    /// <summary>Дисциплина плана, доступная для выбранной группы и семестра.</summary>
    public class ScheduleCurriculumDisciplineDto
    {
        public int DisciplineId { get; set; }
        public string DisciplineName { get; set; } = string.Empty;
        public string? Code { get; set; }
        public bool IsSplitIntoSubgroups { get; set; }

        [JsonPropertyName("planned")]
        public int PlannedHours { get; set; }

        [JsonPropertyName("scheduled")]
        public int ScheduledHours { get; set; }

        [JsonPropertyName("remaining")]
        public int RemainingHours { get; set; }

        public int LessonsScheduled { get; set; }
        public int LessonsRemaining { get; set; }
    }

    /// <summary>Учебный план группы на семестр для редактора расписания.</summary>
    public class ScheduleCurriculumDto
    {
        public bool HasPlan { get; set; }
        public int? CurriculumId { get; set; }
        public string? CurriculumName { get; set; }
        public int SemesterNumber { get; set; }
        public int HoursPerLesson { get; set; }
        public List<ScheduleCurriculumDisciplineDto> Disciplines { get; set; } = new();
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

    /// <summary>Запрос на автоматическую генерацию черновика недели.</summary>
    public class GenerateDraftRequest
    {
        public int GroupId { get; set; }
        public int SemesterNumber { get; set; } = 1;

        /// <summary>Любая дата нужной недели; влияет только на подпись недели.</summary>
        public DateOnly? Date { get; set; }
    }

    /// <summary>Урок, предложенный генератором (ещё не сохранён в БД).</summary>
    public class GeneratedLessonDto
    {
        public DateOnly Date { get; set; }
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
        public int SemesterNumber { get; set; }
    }

    /// <summary>Дисциплина, которую генератор не смог расставить полностью.</summary>
    public class ScheduleGenerationFailureDto
    {
        public int DisciplineId { get; set; }
        public string Discipline { get; set; } = string.Empty;
        public int RequiredLessons { get; set; }
        public int PlacedLessons { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    /// <summary>Результат генерации черновика расписания.</summary>
    public class GenerateDraftResponse
    {
        public int GroupId { get; set; }
        public string GroupNumber { get; set; } = string.Empty;
        public int SemesterNumber { get; set; }
        public bool HasPlan { get; set; }
        public int? CurriculumId { get; set; }
        public string? CurriculumName { get; set; }
        public string? Message { get; set; }
        public string WeekStart { get; set; } = string.Empty;
        public List<GeneratedLessonDto> GeneratedLessons { get; set; } = new();
        public List<ScheduleGenerationFailureDto> FailedLessons { get; set; } = new();
    }

    /// <summary>Пакетное сохранение черновика расписания.</summary>
    public class SaveDraftRequest
    {
        public List<ScheduleEntryRequest> Lessons { get; set; } = new();
    }
}
