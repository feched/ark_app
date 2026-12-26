using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

/// <summary>
/// Сообщения преподавателей методистам: отправка, получение, индикатор
/// непрочитанных и отметка о прочтении.
/// </summary>
public class NotesApiTests
{
    [Fact]
    public async Task Teacher_SendsMessage_AndMethodist_ReceivesAndMarksItRead()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();

        using var teacherClient = ApiTestHelpers.CreateClient(factory);
        var teacherAuth = await ApiTestHelpers.LoginAsync(teacherClient, "teacher");
        teacherClient.WithBearer(teacherAuth.AccessToken);

        var recipients = await teacherClient.GetFromJsonAsync<List<NoteRecipientDto>>(
            "api/notes/recipients");
        Assert.NotNull(recipients);
        var methodist = Assert.Single(recipients!);

        var sent = await teacherClient.PostAsJsonAsync("api/notes", new CreateNoteRequest
        {
            RecipientId = methodist.Id,
            Text = "Нужно перенести занятие в среду."
        });
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);

        var created = await sent.Content.ReadFromJsonAsync<NoteDto>();
        Assert.NotNull(created);
        Assert.Equal("Нужно перенести занятие в среду.", created!.Text);
        Assert.False(created.IsRead);
        Assert.Equal(0, created.Status);
        Assert.Equal("Не прочитано", created.StatusLabel);
        Assert.True(created.ShowStatus);
        Assert.False(created.IsArchived);
        Assert.Equal("message", created.Kind);

        using var methodistClient = ApiTestHelpers.CreateClient(factory);
        var methodistAuth = await ApiTestHelpers.LoginAsync(methodistClient, "methodist");
        methodistClient.WithBearer(methodistAuth.AccessToken);

        var inbox = await methodistClient.GetFromJsonAsync<NoteInboxDto>("api/notes/inbox");
        Assert.NotNull(inbox);
        Assert.Equal(1, inbox!.UnreadCount);
        var message = Assert.Single(inbox.Notes);
        Assert.Equal(created.Id, message.Id);
        Assert.Equal("Нужно перенести занятие в среду.", message.Text);

        var unread = await ApiTestHelpers.ReadJsonAsync(
            await methodistClient.GetAsync("api/notes/unread-count"));
        Assert.Equal(1, unread.GetProperty("count").GetInt32());

        var read = await methodistClient.PostAsync($"api/notes/{message.Id}/read", null);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var afterRead = await ApiTestHelpers.ReadJsonAsync(
            await methodistClient.GetAsync("api/notes/unread-count"));
        Assert.Equal(0, afterRead.GetProperty("count").GetInt32());

        var refreshed = await methodistClient.GetFromJsonAsync<NoteInboxDto>("api/notes/inbox");
        Assert.NotNull(refreshed);
        Assert.Equal(0, refreshed!.UnreadCount);
        var refreshedNote = Assert.Single(refreshed.Notes);
        Assert.True(refreshedNote.IsRead);
        Assert.Equal(1, refreshedNote.Status);
        Assert.Equal("Прочитано", refreshedNote.StatusLabel);
        Assert.False(refreshedNote.IsArchived);
    }

    [Fact]
    public async Task Teacher_SeesOnlyOwnSentMessages()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        await SeedForeignNoteAsync(factory);

        using var teacherClient = ApiTestHelpers.CreateClient(factory);
        var teacherAuth = await ApiTestHelpers.LoginAsync(teacherClient, "teacher");
        teacherClient.WithBearer(teacherAuth.AccessToken);

        var sent = await teacherClient.GetFromJsonAsync<List<NoteDto>>("api/notes/sent");
        Assert.NotNull(sent);
        Assert.Empty(sent!);
    }

    [Fact]
    public async Task Student_CannotSendMessage()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var studentClient = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(studentClient, "student");
        studentClient.WithBearer(auth.AccessToken);

        var response = await studentClient.PostAsJsonAsync("api/notes", new CreateNoteRequest
        {
            RecipientId = 1,
            Text = "Сообщение"
        });

        ApiTestHelpers.AssertForbidden(response);
    }

    [Fact]
    public async Task Teacher_CannotOpenMethodistInbox()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var teacherClient = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(teacherClient, "teacher");
        teacherClient.WithBearer(auth.AccessToken);

        var response = await teacherClient.GetAsync("api/notes/inbox");

        ApiTestHelpers.AssertForbidden(response);
    }

    [Fact]
    public async Task Create_WithEmptyText_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var teacherClient = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(teacherClient, "teacher");
        teacherClient.WithBearer(auth.AccessToken);

        var recipients = await teacherClient.GetFromJsonAsync<List<NoteRecipientDto>>(
            "api/notes/recipients");
        var methodist = Assert.Single(recipients!);

        var response = await teacherClient.PostAsJsonAsync("api/notes", new CreateNoteRequest
        {
            RecipientId = methodist.Id,
            Text = "   "
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task MarkAsRead_ForAnotherRecipient_ReturnsNotFound()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var noteId = await SeedForeignNoteAsync(factory);

        using var methodistClient = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(methodistClient, "methodist");
        methodistClient.WithBearer(auth.AccessToken);

        var response = await methodistClient.PostAsync($"api/notes/{noteId}/read", null);

        // Запись адресована другому методисту, поэтому текущий её не видит.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>Сообщение, отправленное другому преподавателю другому методисту.</summary>
    private static async Task<int> SeedForeignNoteAsync(ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var methodistRole = await db.Roles.FirstAsync(r => r.NameRole == "Methodologist");
        var teacherRole = await db.Roles.FirstAsync(r => r.NameRole == "Teacher");

        var otherMethodist = new User
        {
            Role = methodistRole,
            Login = "methodist-2",
            FirstName = "Ольга",
            LastName = "Сидорова",
            Email = "methodist-2@example.local",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(ApiFactory.TestPassword),
            CreatedAt = DateTime.UtcNow
        };
        var otherTeacher = new User
        {
            Role = teacherRole,
            Login = "teacher-2",
            FirstName = "Игорь",
            LastName = "Кузнецов",
            Email = "teacher-2@example.local",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(ApiFactory.TestPassword),
            CreatedAt = DateTime.UtcNow
        };
        db.Users.AddRange(otherMethodist, otherTeacher);
        await db.SaveChangesAsync();

        var note = new Note
        {
            SenderId = otherTeacher.Id,
            RecipientId = otherMethodist.Id,
            Description = "Чужое сообщение",
            CreatedAt = DateTime.UtcNow,
            Status = 0
        };
        db.Notes.Add(note);
        await db.SaveChangesAsync();

        return note.Id;
    }
}
