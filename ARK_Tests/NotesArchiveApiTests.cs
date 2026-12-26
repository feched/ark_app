using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

/// <summary>
/// Архив уведомлений и статусы (не прочитано → прочитано → выполнено):
/// видимость у методиста и администратора, права и скрытие статуса в архиве.
/// </summary>
public class NotesArchiveApiTests
{
    [Fact]
    public async Task Statuses_Unread_Read_Done_MovesNoteToArchive_AndHidesStatus()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var teacherClient = await LoginAsync(factory, "teacher");
        var methodistClient = await LoginAsync(factory, "methodist");

        var methodist = await GetSingleMethodistAsync(teacherClient);
        var noteId = await SendNoteAsync(teacherClient, methodist.Id, "Прошу отменить пару в среду.");

        // 1. Не прочитано — статус виден.
        var active = await GetInboxAsync(methodistClient, archived: false);
        Assert.Equal(1, active.UnreadCount);
        Assert.Equal(0, active.ArchivedCount);
        var unreadNote = Assert.Single(active.Notes);
        Assert.Equal(0, unreadNote.Status);
        Assert.Equal("Не прочитано", unreadNote.StatusLabel);
        Assert.True(unreadNote.ShowStatus);
        Assert.False(unreadNote.IsArchived);
        Assert.False(unreadNote.IsRead);

        // 2. Прочитано — статус меняется, уведомление остаётся в актуальных.
        var read = await methodistClient.PostAsync($"api/notes/{noteId}/read", null);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        active = await GetInboxAsync(methodistClient, archived: false);
        Assert.Equal(0, active.UnreadCount);
        var readNote = Assert.Single(active.Notes);
        Assert.Equal(1, readNote.Status);
        Assert.Equal("Прочитано", readNote.StatusLabel);
        Assert.True(readNote.IsRead);
        Assert.False(readNote.IsArchived);

        // 3. Выполнено — уходит из актуальных в архив.
        var complete = await methodistClient.PostAsync($"api/notes/{noteId}/complete", null);
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        var completeJson = await ApiTestHelpers.ReadJsonAsync(complete);
        Assert.Equal(2, completeJson.GetProperty("status").GetInt32());
        Assert.True(completeJson.GetProperty("isArchived").GetBoolean());

        active = await GetInboxAsync(methodistClient, archived: false);
        Assert.Equal(0, active.UnreadCount);
        Assert.Equal(1, active.ArchivedCount);
        Assert.Empty(active.Notes);

        // 4. В архиве статус клиенту не отдаётся.
        var archive = await GetInboxAsync(methodistClient, archived: true);
        Assert.True(archive.Archived);
        Assert.Equal(1, archive.ArchivedCount);
        var archivedNote = Assert.Single(archive.Notes);
        Assert.Equal(noteId, archivedNote.Id);
        Assert.Null(archivedNote.Status);
        Assert.Equal(string.Empty, archivedNote.StatusLabel);
        Assert.False(archivedNote.ShowStatus);
        Assert.True(archivedNote.IsArchived);
        Assert.NotNull(archivedNote.CompletedAt);
        Assert.NotNull(archivedNote.CompletedBy);
        Assert.True(archivedNote.IsRead);

        var unread = await ApiTestHelpers.ReadJsonAsync(
            await methodistClient.GetAsync("api/notes/unread-count"));
        Assert.Equal(0, unread.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Admin_SeesAllTeacherNotes_AndCanProcessAny()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var teacherClient = await LoginAsync(factory, "teacher");
        var methodistClient = await LoginAsync(factory, "methodist");
        var adminClient = await LoginAsync(factory, "admin");

        var methodist = await GetSingleMethodistAsync(teacherClient);
        var firstId = await SendNoteAsync(teacherClient, methodist.Id, "Первое уведомление");

        // Уведомление другому методисту (второму) — методист его не видит, админ видит.
        var foreignId = await SeedForeignNoteAsync(factory, methodist.Id);

        var adminInbox = await GetInboxAsync(adminClient, archived: false);
        Assert.Equal(2, adminInbox.UnreadCount);
        Assert.Equal(2, adminInbox.Notes.Count);
        Assert.Contains(adminInbox.Notes, n => n.Id == firstId);
        Assert.Contains(adminInbox.Notes, n => n.Id == foreignId);

        var adminUnread = await ApiTestHelpers.ReadJsonAsync(
            await adminClient.GetAsync("api/notes/unread-count"));
        Assert.Equal(2, adminUnread.GetProperty("count").GetInt32());

        // Методист видит только своё.
        var methodistInbox = await GetInboxAsync(methodistClient, archived: false);
        Assert.Single(methodistInbox.Notes);
        Assert.Equal(firstId, methodistInbox.Notes[0].Id);

        // Админ читает и выполняет чужое (адресованное второму методисту) уведомление.
        Assert.Equal(HttpStatusCode.OK,
            (await adminClient.PostAsync($"api/notes/{foreignId}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await adminClient.PostAsync($"api/notes/{foreignId}/complete", null)).StatusCode);

        var adminArchive = await GetInboxAsync(adminClient, archived: true);
        var archived = Assert.Single(adminArchive.Notes);
        Assert.Equal(foreignId, archived.Id);
        Assert.False(archived.ShowStatus);
        Assert.Null(archived.Status);

        // Админ выполняет и первое уведомление.
        Assert.Equal(HttpStatusCode.OK,
            (await adminClient.PostAsync($"api/notes/{firstId}/complete", null)).StatusCode);
        Assert.Equal(0, (await GetInboxAsync(adminClient, archived: false)).Notes.Count);
        Assert.Equal(2, (await GetInboxAsync(adminClient, archived: true)).Notes.Count);
    }

    [Fact]
    public async Task Teacher_SentShowsAllStatuses_AndArchiveHidesStatus()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var teacherClient = await LoginAsync(factory, "teacher");
        var methodistClient = await LoginAsync(factory, "methodist");

        var methodist = await GetSingleMethodistAsync(teacherClient);
        var noteId = await SendNoteAsync(teacherClient, methodist.Id, "Сообщение со статусами");

        var sent = await teacherClient.GetFromJsonAsync<List<NoteDto>>("api/notes/sent");
        Assert.NotNull(sent);
        var unread = Assert.Single(sent!);
        Assert.Equal(0, unread.Status);
        Assert.Equal("Не прочитано", unread.StatusLabel);
        Assert.True(unread.ShowStatus);

        await methodistClient.PostAsync($"api/notes/{noteId}/read", null);
        sent = await teacherClient.GetFromJsonAsync<List<NoteDto>>("api/notes/sent");
        var read = Assert.Single(sent!);
        Assert.Equal(1, read.Status);
        Assert.Equal("Прочитано", read.StatusLabel);
        Assert.True(read.IsRead);

        await methodistClient.PostAsync($"api/notes/{noteId}/complete", null);
        sent = await teacherClient.GetFromJsonAsync<List<NoteDto>>("api/notes/sent");
        var done = Assert.Single(sent!);
        Assert.Equal(2, done.Status);
        Assert.Equal("Выполнено", done.StatusLabel);
        Assert.True(done.ShowStatus);
        Assert.True(done.IsRead);
        Assert.True(done.IsArchived);

        // Архивная секция преподавателя: статус скрыт.
        var archivedSent = await teacherClient.GetFromJsonAsync<List<NoteDto>>("api/notes/sent?archived=true");
        var archived = Assert.Single(archivedSent!);
        Assert.Equal(noteId, archived.Id);
        Assert.Null(archived.Status);
        Assert.False(archived.ShowStatus);
        Assert.Equal(string.Empty, archived.StatusLabel);
        Assert.True(archived.IsArchived);
    }

    [Fact]
    public async Task Methodist_CannotProcessForeignNote_AndTeacherCannotChangeStatuses()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var methodistClient = await LoginAsync(factory, "methodist");
        var teacherClient = await LoginAsync(factory, "teacher");

        var methodistId = (await GetSingleMethodistAsync(teacherClient)).Id;
        var foreignId = await SeedForeignNoteAsync(factory, methodistId);

        // Методист не может выполнить чужое уведомление.
        var foreignComplete = await methodistClient.PostAsync($"api/notes/{foreignId}/complete", null);
        Assert.Equal(HttpStatusCode.NotFound, foreignComplete.StatusCode);

        // Преподаватель не может ни читать, ни выполнять уведомления.
        ApiTestHelpers.AssertForbidden(
            await teacherClient.PostAsync($"api/notes/{foreignId}/read", null));
        ApiTestHelpers.AssertForbidden(
            await teacherClient.PostAsync($"api/notes/{foreignId}/complete", null));

        // Студент — тоже.
        using var studentClient = ApiTestHelpers.CreateClient(factory);
        var studentAuth = await ApiTestHelpers.LoginAsync(studentClient, "student");
        studentClient.WithBearer(studentAuth.AccessToken);
        ApiTestHelpers.AssertForbidden(
            await studentClient.PostAsync($"api/notes/{foreignId}/complete", null));
    }

    [Fact]
    public async Task Complete_IsIdempotent_AndReadAfterComplete_DoesNotRevertStatus()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var teacherClient = await LoginAsync(factory, "teacher");
        var methodistClient = await LoginAsync(factory, "methodist");

        var methodist = await GetSingleMethodistAsync(teacherClient);
        var noteId = await SendNoteAsync(teacherClient, methodist.Id, "Будет выполнено дважды");

        Assert.Equal(HttpStatusCode.OK,
            (await methodistClient.PostAsync($"api/notes/{noteId}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await methodistClient.PostAsync($"api/notes/{noteId}/complete", null)).StatusCode);

        // Прочтение не возвращает выполненное уведомление в актуальные.
        Assert.Equal(HttpStatusCode.OK,
            (await methodistClient.PostAsync($"api/notes/{noteId}/read", null)).StatusCode);

        var active = await GetInboxAsync(methodistClient, archived: false);
        Assert.Empty(active.Notes);
        var archive = await GetInboxAsync(methodistClient, archived: true);
        Assert.Single(archive.Notes);
    }

    [Fact]
    public async Task Teacher_SendsCancelLessonNotification_WithLessonContext()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var teacherClient = await LoginAsync(factory, "teacher");
        var methodistClient = await LoginAsync(factory, "methodist");

        var methodist = await GetSingleMethodistAsync(teacherClient);
        var lessonDate = new DateOnly(2026, 12, 28);

        var response = await teacherClient.PostAsJsonAsync("api/notes", new CreateNoteRequest
        {
            RecipientId = methodist.Id,
            Text = string.Empty, // для отмены пары текст соберётся из контекста
            Kind = "cancel_lesson",
            LessonDate = lessonDate,
            LessonNumber = "2",
            GroupName = "ИС-21"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<NoteDto>();
        Assert.NotNull(created);
        Assert.Equal("cancel_lesson", created!.Kind);
        Assert.Equal(lessonDate, created.LessonDate);
        Assert.Equal("2", created.LessonNumber);
        Assert.Equal("ИС-21", created.GroupName);
        Assert.Contains("Отмена занятия", created.Text);
        Assert.Contains("28.12.2026", created.Text);

        var inbox = await GetInboxAsync(methodistClient, archived: false);
        var note = Assert.Single(inbox.Notes);
        Assert.Equal("cancel_lesson", note.Kind);
        Assert.Equal("2", note.LessonNumber);
        Assert.Equal("ИС-21", note.GroupName);
        Assert.Equal(lessonDate, note.LessonDate);
    }

    [Fact]
    public async Task Create_WithUnknownKind_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var teacherClient = await LoginAsync(factory, "teacher");
        var methodist = await GetSingleMethodistAsync(teacherClient);

        var response = await teacherClient.PostAsJsonAsync("api/notes", new CreateNoteRequest
        {
            RecipientId = methodist.Id,
            Text = "Текст",
            Kind = "unknown-kind"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<HttpClient> LoginAsync(ApiFactory factory, string login)
    {
        var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, login);
        client.WithBearer(auth.AccessToken);
        return client;
    }

    private static async Task<NoteRecipientDto> GetSingleMethodistAsync(HttpClient teacherClient)
    {
        var recipients = await teacherClient.GetFromJsonAsync<List<NoteRecipientDto>>(
            "api/notes/recipients");
        Assert.NotNull(recipients);
        return Assert.Single(recipients!);
    }

    private static async Task<int> SendNoteAsync(HttpClient teacherClient, int recipientId, string text)
    {
        var response = await teacherClient.PostAsJsonAsync("api/notes", new CreateNoteRequest
        {
            RecipientId = recipientId,
            Text = text
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<NoteDto>();
        Assert.NotNull(created);
        return created!.Id;
    }

    private static async Task<NoteInboxDto> GetInboxAsync(HttpClient client, bool archived)
    {
        var url = archived ? "api/notes/inbox?archived=true" : "api/notes/inbox";
        var inbox = await client.GetFromJsonAsync<NoteInboxDto>(url);
        Assert.NotNull(inbox);
        return inbox!;
    }

    /// <summary>Уведомление другому методисту от другого преподавателя.</summary>
    private static async Task<int> SeedForeignNoteAsync(ApiFactory factory, int existingMethodistId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var methodistRole = await db.Roles.FirstAsync(r => r.NameRole == "Methodologist");
        var teacherRole = await db.Roles.FirstAsync(r => r.NameRole == "Teacher");

        var otherMethodist = new User
        {
            Role = methodistRole,
            Login = "methodist-archive-2",
            FirstName = "Ольга",
            LastName = "Сидорова",
            Email = "methodist-archive-2@example.local",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(ApiFactory.TestPassword),
            CreatedAt = DateTime.UtcNow
        };
        var otherTeacher = new User
        {
            Role = teacherRole,
            Login = "teacher-archive-2",
            FirstName = "Игорь",
            LastName = "Кузнецов",
            Email = "teacher-archive-2@example.local",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(ApiFactory.TestPassword),
            CreatedAt = DateTime.UtcNow
        };
        db.Users.AddRange(otherMethodist, otherTeacher);
        await db.SaveChangesAsync();

        var note = new Note
        {
            SenderId = otherTeacher.Id,
            RecipientId = otherMethodist.Id != existingMethodistId
                ? otherMethodist.Id
                : otherMethodist.Id,
            Description = "Уведомление другому методисту",
            CreatedAt = DateTime.UtcNow,
            Status = 0,
            Kind = "message"
        };
        db.Notes.Add(note);
        await db.SaveChangesAsync();

        return note.Id;
    }
}
