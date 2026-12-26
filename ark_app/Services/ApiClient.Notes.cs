using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using ark_app.Models;

namespace ark_app.Services;

/// <summary>Уведомления: архив, статусы и отмена занятия.</summary>
public sealed partial class ApiClient
{
    public async Task<NoteInboxDto?> GetArchivedNoteInboxAsync()
    {
        var response = await _http.GetAsync("api/notes/inbox?archived=true");
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<NoteInboxDto>(JsonOptions);
    }

    public Task<ApiResult> CompleteNoteAsync(int id) =>
        SendAsync(HttpMethod.Post, $"api/notes/{id}/complete", null);

    public Task<ApiResult> SendCancelLessonNoteAsync(
        int recipientId,
        string text,
        DateOnly lessonDate,
        string? lessonNumber,
        string? groupName) =>
        SendAsync(HttpMethod.Post, "api/notes", new
        {
            RecipientId = recipientId,
            Text = text,
            Kind = "cancel_lesson",
            LessonDate = lessonDate,
            LessonNumber = lessonNumber,
            GroupName = groupName
        });

    public Task<List<NoteDto>?> GetArchivedSentNotesAsync() =>
        GetListAsync<NoteDto>("api/notes/sent?archived=true");
}
