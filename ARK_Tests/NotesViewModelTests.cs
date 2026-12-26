using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;

namespace ARK_Tests;

/// <summary>
/// Секция уведомлений методиста/администратора: загрузка входящих, статусы,
/// перенос в архив по «Выполнено» и скрытие статуса в архиве.
/// </summary>
public class NotesViewModelTests
{
    private static NoteInboxDto SampleInbox(int unread, int archived, params NoteDto[] notes) => new()
    {
        UnreadCount = unread,
        ArchivedCount = archived,
        Archived = false,
        Notes = notes.ToList()
    };

    private static NoteDto SampleNote(int id, bool isRead, bool archived = false) => new()
    {
        Id = id,
        SenderName = "Иванов И. И.",
        RecipientName = "Тестов Т. Т.",
        Text = "Прошу отменить пару",
        CreatedAt = new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc),
        IsRead = isRead,
        Status = archived ? null : (isRead ? 1 : 0),
        StatusLabel = archived ? string.Empty : (isRead ? "Прочитано" : "Не прочитано"),
        ShowStatus = !archived,
        IsArchived = archived,
        Kind = "message"
    };

    [Fact]
    public async Task Open_LoadsInbox_AndUpdatesUnreadCounter()
    {
        var api = Substitute.For<IApiClient>();
        api.GetNoteInboxAsync().Returns(SampleInbox(1, 0, SampleNote(1, isRead: false)));
        api.GetUnreadNoteCountAsync().Returns(1);

        var vm = new NotesSectionViewModel(api, autoLoad: false);
        await vm.RefreshUnreadAsync();
        Assert.Equal(1, vm.UnreadCount);
        Assert.True(vm.HasUnread);
        Assert.Equal("1", vm.UnreadLabel);

        await vm.OpenCommand.ExecuteAsync(null);

        Assert.True(vm.IsOpen);
        Assert.False(vm.IsArchiveTab);
        Assert.Single(vm.Notes);
        Assert.True(vm.HasNotes);
        Assert.Equal("Не прочитано", vm.Notes[0].StatusText);
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task MarkRead_UpdatesStatus_AndReloadsInbox()
    {
        var api = Substitute.For<IApiClient>();
        api.GetNoteInboxAsync().Returns(
            SampleInbox(1, 0, SampleNote(1, isRead: false)),
            SampleInbox(0, 0, SampleNote(1, isRead: true)));
        api.MarkNoteReadAsync(1).Returns(ApiResult.Ok());

        var vm = new NotesSectionViewModel(api, autoLoad: false);
        await vm.OpenCommand.ExecuteAsync(null);
        await vm.MarkReadCommand.ExecuteAsync(vm.Notes[0]);

        await api.Received(1).MarkNoteReadAsync(1);
        Assert.Equal(0, vm.UnreadCount);
        Assert.False(vm.HasUnread);
        Assert.Equal("Прочитано", vm.Notes[0].StatusText);
        Assert.True(vm.Notes[0].ShowStatus);
    }

    [Fact]
    public async Task Complete_MovesNoteToArchive_AndArchiveHidesStatus()
    {
        var api = Substitute.For<IApiClient>();
        api.GetNoteInboxAsync().Returns(
            SampleInbox(1, 0, SampleNote(1, isRead: false)),
            SampleInbox(0, 1));
        api.CompleteNoteAsync(1).Returns(ApiResult.Ok());
        api.GetArchivedNoteInboxAsync().Returns(
            SampleInbox(0, 1, SampleNote(1, isRead: true, archived: true)));

        var vm = new NotesSectionViewModel(api, autoLoad: false);
        await vm.OpenCommand.ExecuteAsync(null);
        await vm.CompleteCommand.ExecuteAsync(vm.Notes[0]);

        await api.Received(1).CompleteNoteAsync(1);
        Assert.Empty(vm.Notes);
        Assert.Equal(1, vm.ArchivedCount);
        Assert.Equal("Архив (1)", vm.ArchivedCountLabel);
        Assert.True(vm.HasStatusMessage);

        await vm.ShowArchiveCommand.ExecuteAsync(null);

        Assert.True(vm.IsArchiveTab);
        Assert.False(vm.IsInboxTab);
        var archived = Assert.Single(vm.Notes);
        Assert.True(archived.IsArchived);
        Assert.False(archived.ShowStatus);
        Assert.Equal(string.Empty, archived.StatusText);
        Assert.False(archived.HasVisibleStatus);
    }

    [Fact]
    public async Task Complete_WhenApiFails_ShowsError_AndKeepsNote()
    {
        var api = Substitute.For<IApiClient>();
        api.GetNoteInboxAsync().Returns(SampleInbox(1, 0, SampleNote(1, isRead: false)));
        api.CompleteNoteAsync(1).Returns(ApiResult.Fail("Нет прав"));

        var vm = new NotesSectionViewModel(api, autoLoad: false);
        await vm.OpenCommand.ExecuteAsync(null);
        await vm.CompleteCommand.ExecuteAsync(vm.Notes[0]);

        Assert.True(vm.HasError);
        Assert.Equal("Нет прав", vm.Error);
        Assert.Single(vm.Notes);
    }

    [Fact]
    public async Task AdminViewModel_HasNotesSection()
    {
        var api = Substitute.For<IApiClient>();
        api.GetUnreadNoteCountAsync().Returns(3);

        var vm = new AdminViewModel(api, () => Task.CompletedTask);
        await vm.Notes.RefreshUnreadAsync();

        Assert.Equal(3, vm.Notes.UnreadCount);
        Assert.True(vm.Notes.HasUnread);
        Assert.Equal("Администратор", vm.RoleTitle);
    }

    [Fact]
    public async Task ModeratorViewModel_HasNotesSection()
    {
        var api = Substitute.For<IApiClient>();
        api.CurrentUserRole.Returns("Methodologist");
        api.GetNoteInboxAsync().Returns(SampleInbox(1, 0, SampleNote(1, isRead: false)));

        var vm = new ModeratorViewModel(api, () => Task.CompletedTask);
        await vm.Notes.OpenCommand.ExecuteAsync(null);

        Assert.Equal("Методист", vm.RoleTitle);
        Assert.True(vm.Notes.IsOpen);
        Assert.Single(vm.Notes.Notes);
    }
}
