using ark_app.Models;

namespace ark_app.Services;

public partial interface IApiClient
{
    string? CurrentUserRole { get; }
    bool IsAuthenticated { get; }

    Task<bool> LoginAsync(string login, string password, bool rememberMe);
    Task<bool> TryRestoreSessionAsync();
    Task LogoutAsync();

    // Справочники и расписание
    Task<List<GroupDto>?> GetGroupsAsync(int? corpusId = null);
    Task<List<CorpusDto>?> GetCorpusesAsync();
    Task<List<CourseDto>?> GetCoursesAsync();
    Task<List<SpecializationDto>?> GetSpecializationsAsync();
    Task<GroupScheduleDto?> GetGroupScheduleAsync(int groupId, DateTime? date = null, int? semester = null);
    Task<TeacherScheduleDto?> GetMyTeacherScheduleAsync(DateTime? date = null, int? semester = null);
    Task<CorpusScheduleDto?> GetCorpusScheduleAsync(int corpusId, DateTime date, int? semester = null);
    Task<TeacherDisciplinesDto?> GetTeacherDisciplinesAsync(int teacherId);
    Task<ScheduleCurriculumDto?> GetScheduleCurriculumAsync(int groupId, int semester);
    Task<RemainingHoursDto?> GetRemainingHoursAsync(int groupId, int disciplineId, int semester);
    Task<List<ScheduleLessonDto>?> GetLessonsAsync(int corpusId);
    Task<List<TeacherDto>?> GetTeachersAsync(
        int? disciplineId = null,
        int? groupId = null,
        int? subgroupId = null,
        string? lessonType = null,
        int? semester = null);
    Task<List<CabinetDto>?> GetLookupCabinetsAsync(int? corpusId = null);
    Task<ScheduleSaveResult> CreateScheduleEntryAsync(ScheduleEntryRequest request);
    Task<ScheduleSaveResult> UpdateScheduleEntryAsync(int id, ScheduleEntryRequest request);
    Task<ApiResult> DeleteScheduleEntryAsync(int id);
    Task<ScheduleSpecialResult> PlaceScheduleSpecialAsync(ScheduleSpecialRequest request);
    Task<ApiResult> RemoveScheduleSpecialAsync(
        DateOnly date,
        int groupId,
        string kind,
        string? practiceType = null,
        int? entryId = null);
    Task<ApiResult> SetScheduleReplacementAsync(int entryId, int teacherId);
    Task<ApiResult> RemoveScheduleReplacementAsync(int entryId);
    Task<ScheduleDraftResult> GenerateScheduleDraftAsync(int groupId, int semester, DateTime? date = null);
    Task<ScheduleSaveResult> SaveScheduleDraftAsync(List<ScheduleEntryRequest> lessons);
    Task<bool> CreateGroupAsync(string numberGroup, int corpusId, int specId, int courseId);
    Task<bool> CreateCabinetAsync(string numCab);
    Task<List<DisciplineDto>?> GetDisciplinesAsync();
    Task<bool> CreateDisciplineAsync(string name);
    Task<List<CabinetDto>?> GetCabinetsAsync();

    // Административный модуль M3
    Task<List<UserDto>?> GetUsersAsync();
    Task<List<RoleDto>?> GetRolesAsync();
    Task<ApiResult> CreateUserAsync(CreateUserRequest request);
    Task<ApiResult> UpdateUserAsync(int id, UpdateUserRequest request);

    Task<List<BuildingDto>?> GetBuildingsAsync();
    Task<ApiResult> CreateBuildingAsync(CorpusRequest request);
    Task<ApiResult> UpdateBuildingAsync(int id, CorpusRequest request);

    Task<List<LessonTimeDto>?> GetLessonTimesAsync(int? corpusId = null);
    Task<ApiResult> CreateLessonTimeAsync(LessonTimeRequest request);
    Task<ApiResult> UpdateLessonTimeAsync(int id, LessonTimeRequest request);

    Task<ApiResult> CreateGroupAdminAsync(string numberGroup, int corpusId, int specId, int courseId);
    Task<ApiResult> UpdateGroupAsync(int id, string numberGroup, int corpusId, int specId, int courseId);

    Task<ApiResult> CreateCabinetAdminAsync(CabinetRequest request);
    Task<ApiResult> UpdateCabinetAsync(int id, CabinetRequest request);

    Task<ApiResult> CreateDisciplineAdminAsync(DisciplineRequest request);
    Task<ApiResult> UpdateDisciplineAsync(int id, DisciplineRequest request);

    // M4: специализации, подгруппы и типы кабинетов
    Task<ApiResult> CreateSpecializationAsync(SpecializationRequest request);
    Task<ApiResult> UpdateSpecializationAsync(int id, SpecializationRequest request);

    Task<List<SubgroupDto>?> GetSubgroupsAsync(int? groupId = null);
    Task<ApiResult> CreateSubgroupAsync(SubgroupRequest request);
    Task<ApiResult> UpdateSubgroupAsync(int id, SubgroupRequest request);

    Task<List<CabinetTypeDto>?> GetCabinetTypesAsync();

    Task<List<CurriculumDto>?> GetCurriculaAsync();
    Task<CurriculumDetailDto?> GetCurriculumAsync(int id);
    Task<ApiResult> CreateCurriculumAsync(CurriculumRequest request);
    Task<ApiResult> UpdateCurriculumAsync(int id, CurriculumRequest request);
    Task<ApiResult> AddCurriculumItemAsync(int curriculumId, CurriculumItemRequest request);
    Task<ApiResult> UpdateCurriculumItemAsync(int itemId, CurriculumItemRequest request);
    Task<ApiResult> DeleteCurriculumItemAsync(int itemId);
    Task<CurriculumImportPreviewResult> ImportCurriculumPreviewAsync(int curriculumId, string fileName, byte[] content);
    Task<ApiResult> ConfirmCurriculumImportAsync(CurriculumImportConfirmRequest request);

    // Общие операции удаления с предварительной проверкой зависимостей.
    Task<DependencyInfo?> GetDependenciesAsync(string resource, int id);
    Task<ApiResult> DeleteAsync(string resource, int id, bool cascade = false);

    // Нагрузка преподавателей: закрепление дисциплин учебного плана.
    Task<List<WorkloadDto>?> GetWorkloadsAsync(int? teacherId = null, int? disciplineId = null);
    Task<ApiResult> CreateWorkloadAsync(WorkloadRequest request);
    Task<ApiResult> DeleteWorkloadAsync(int id);
    Task<List<TeacherSpecializationDto>?> GetTeacherSpecializationsAsync(int? teacherId = null);
    Task<ApiResult> CreateTeacherSpecializationAsync(TeacherSpecializationRequest request);
    Task<ApiResult> DeleteTeacherSpecializationAsync(int id);

    // Классные руководители групп (M17).
    Task<List<ClassTeacherDto>?> GetClassTeachersAsync();
    Task<ApiResult> AssignClassTeacherAsync(int groupId, int teacherId);
    Task<ApiResult> UnassignClassTeacherAsync(int groupId);

    // Сообщения преподавателей методистам.
    Task<List<NoteRecipientDto>?> GetNoteRecipientsAsync();
    Task<ApiResult> SendNoteAsync(int recipientId, string text);
    Task<NoteInboxDto?> GetNoteInboxAsync();
    Task<List<NoteDto>?> GetSentNotesAsync();
    Task<int> GetUnreadNoteCountAsync();
    Task<ApiResult> MarkNoteReadAsync(int id);
}
