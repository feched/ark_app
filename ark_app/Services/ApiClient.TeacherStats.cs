using System.Globalization;
using System.Net.Http.Json;
using ark_app.Models;

namespace ark_app.Services;

/// <summary>
/// Реализация клиентских методов статистики преподавателя (правки 9 и 11).
/// Вынесена в отдельный partial-файл, чтобы не пересекаться с правками
/// основного <c>ApiClient.cs</c>.
/// </summary>
public sealed partial class ApiClient
{
    public async Task<TeacherDisciplineStatsDto?> GetTeacherDisciplineStatsAsync(
        int teacherId,
        int disciplineId) =>
        await _http.GetFromJsonAsync<TeacherDisciplineStatsDto>(
            $"api/teacher/{teacherId}/disciplines/{disciplineId}/stats");

    public async Task<TeacherYearStatsDto?> GetTeacherYearStatsAsync(int teacherId, int year) =>
        await _http.GetFromJsonAsync<TeacherYearStatsDto>(
            $"api/teacher/{teacherId}/year-stats?year={year.ToString(CultureInfo.InvariantCulture)}");
}
