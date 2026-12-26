using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ark_app.Models;

namespace ark_app.Services;

/// <summary>
/// Уведомления: архив и статусы. Часть IApiClient, вынесенная в отдельный
/// partial-файл, чтобы не пересекаться с основным описанием интерфейса.
/// </summary>
public partial interface IApiClient
{
    /// <summary>Архив входящих уведомлений (выполненные); статус в архиве скрыт.</summary>
    Task<NoteInboxDto?> GetArchivedNoteInboxAsync();

    /// <summary>Отмечает уведомление выполненным — оно уходит в архив.</summary>
    Task<ApiResult> CompleteNoteAsync(int id);

    /// <summary>Отправка уведомления с контекстом отмены занятия.</summary>
    Task<ApiResult> SendCancelLessonNoteAsync(
        int recipientId,
        string text,
        DateOnly lessonDate,
        string? lessonNumber,
        string? groupName);

    /// <summary>Архив отправленных уведомлений преподавателя (статус скрыт).</summary>
    Task<List<NoteDto>?> GetArchivedSentNotesAsync();
}
