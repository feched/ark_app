using ark_app.Models;

namespace ark_app.Services;

public interface IApiClient
{
    string? CurrentUserRole { get; }
    bool IsAuthenticated { get; }

    Task<bool> LoginAsync(string login, string password, bool rememberMe);
    Task<bool> TryRestoreSessionAsync();
    Task LogoutAsync();

    Task<List<GroupDto>?> GetGroupsAsync();
    Task<List<CorpusDto>?> GetCorpusesAsync();
    Task<List<CourseDto>?> GetCoursesAsync();
    Task<List<SpecializationDto>?> GetSpecializationsAsync();
    Task<List<ScheduleItemDto>?> GetGroupScheduleAsync(int groupId);
    Task<bool> CreateGroupAsync(string numberGroup, int corpusId, int specId, int courseId);
    Task<bool> CreateCabinetAsync(string numCab);
    Task<List<DisciplineDto>?> GetDisciplinesAsync();
    Task<bool> CreateDisciplineAsync(string name);
    Task<List<CabinetDto>?> GetCabinetsAsync();
}
