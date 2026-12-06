using ark_app.Models;

namespace ark_app.Services;

public interface IApiClient
{
    string? CurrentUserRole { get; }
    bool IsAuthenticated { get; }

    Task<bool> LoginAsync(string login, string password, bool rememberMe);
    Task<bool> TryRestoreSessionAsync();
    Task LogoutAsync();

    Task<List<GroupDto>?> GetGroupsAsync(int? corpusId = null);
    Task<List<CorpusDto>?> GetCorpusesAsync();
    Task<List<CourseDto>?> GetCoursesAsync();
    Task<List<SpecializationDto>?> GetSpecializationsAsync();
    Task<GroupScheduleDto?> GetGroupScheduleAsync(int groupId, DateTime? date = null);
    Task<CorpusScheduleDto?> GetCorpusScheduleAsync(int corpusId, DateTime date);
    Task<List<ScheduleLessonDto>?> GetLessonsAsync(int corpusId);
    Task<List<TeacherDto>?> GetTeachersAsync();
    Task<List<CabinetDto>?> GetLookupCabinetsAsync(int? corpusId = null);
    Task<ScheduleSaveResult> CreateScheduleEntryAsync(ScheduleEntryRequest request);
    Task<ScheduleSaveResult> UpdateScheduleEntryAsync(int id, ScheduleEntryRequest request);
    Task<bool> CreateGroupAsync(string numberGroup, int corpusId, int specId, int courseId);
    Task<bool> CreateCabinetAsync(string numCab);
    Task<List<DisciplineDto>?> GetDisciplinesAsync();
    Task<bool> CreateDisciplineAsync(string name);
    Task<List<CabinetDto>?> GetCabinetsAsync();
}
