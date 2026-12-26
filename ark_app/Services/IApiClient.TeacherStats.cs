using ark_app.Models;

namespace ark_app.Services;

/// <summary>
/// Клиентские методы статистики преподавателя (правки 9 и 11).
/// Вынесены в отдельный partial-файл, чтобы не пересекаться с правками
/// основного <c>IApiClient.cs</c>.
/// </summary>
public partial interface IApiClient
{
    Task<TeacherDisciplineStatsDto?> GetTeacherDisciplineStatsAsync(int teacherId, int disciplineId);

    Task<TeacherYearStatsDto?> GetTeacherYearStatsAsync(int teacherId, int year);
}
