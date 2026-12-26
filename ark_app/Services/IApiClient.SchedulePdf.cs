using ark_app.Models;

namespace ark_app.Services;

public partial interface IApiClient
{
    /// <summary>
    /// Скачивает PDF общего расписания на выбранный день.
    /// <paramref name="groupId"/> = null или 0 — все группы корпуса.
    /// </summary>
    Task<SchedulePdfResult> DownloadSchedulePdfAsync(
        int corpusId,
        DateTime date,
        int? groupId = null,
        int? semester = null);
}
