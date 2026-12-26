using System.Net.Http;
using ark_app.Models;
using ark_app.Services;
using ark_app.ViewModels;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ARK_Tests;

public class LoginViewModelTests
{
    [Fact]
    public void Constructor_Defaults_RememberMeAndSlides()
    {
        var api = Substitute.For<IApiClient>();
        var vm = new LoginViewModel(api, new FakeCredentialsStore());

        Assert.True(vm.RememberMe);
        Assert.Equal(0, vm.SlideIndex);
        Assert.Equal("01 / 04", vm.SlideLabel);
        Assert.False(vm.IsLoading);
        Assert.Null(vm.ErrorMessage);
        Assert.False(vm.HasSavedCredentials);
        Assert.Empty(vm.SavedCredentials);
    }

    [Fact]
    public void Constructor_LoadsSavedCredentials_AndHasSavedCredentialsIsTrue()
    {
        var store = new FakeCredentialsStore();
        store.Save("teacher", "secret");

        var vm = new LoginViewModel(Substitute.For<IApiClient>(), store);

        Assert.True(vm.HasSavedCredentials);
        Assert.Single(vm.SavedCredentials);
        Assert.Equal("teacher", vm.SavedCredentials[0].Login);
    }

    [Fact]
    public async Task Login_WithEmptyFields_SetsValidationError_AndSkipsApi()
    {
        var api = Substitute.For<IApiClient>();
        var vm = new LoginViewModel(api, new FakeCredentialsStore());

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Введите логин и пароль", vm.ErrorMessage);
        await api.DidNotReceiveWithAnyArgs().LoginAsync(default!, default!, default);
    }

    [Fact]
    public async Task Login_WhenApiSucceeds_RaisesSuccessWithRole()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync("methodist", "secret", true).Returns(true);
        api.CurrentUserRole.Returns("Methodologist");

        var vm = new LoginViewModel(api, new FakeCredentialsStore());
        string? role = null;
        vm.OnLoginSuccess += value => role = value;

        vm.Login = "  methodist  ";
        vm.Password = "secret";
        vm.RememberMe = true;

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Null(vm.ErrorMessage);
        Assert.False(vm.IsLoading);
        Assert.Equal("Methodologist", role);
        await api.Received(1).LoginAsync("methodist", "secret", true);
    }

    [Fact]
    public async Task Login_WhenApiSucceeds_SavesCredentials_AndUpdatesList()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync(default!, default!, default).ReturnsForAnyArgs(true);
        api.CurrentUserRole.Returns("Teacher");
        var store = new FakeCredentialsStore();

        var vm = new LoginViewModel(api, store)
        {
            Login = "  teacher  ",
            Password = "secret"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        var saved = Assert.Single(store.Items);
        Assert.Equal("teacher", saved.Login);
        Assert.Equal("secret", saved.Password);
        Assert.True(vm.HasSavedCredentials);
        Assert.Equal("teacher", Assert.Single(vm.SavedCredentials).Login);
    }

    [Fact]
    public async Task Login_WhenApiSucceedsWithNewPassword_UpdatesExistingRecord_NoDuplicate()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync(default!, default!, default).ReturnsForAnyArgs(true);
        api.CurrentUserRole.Returns("Teacher");
        var store = new FakeCredentialsStore();
        store.Save("teacher", "old-password");

        var vm = new LoginViewModel(api, store)
        {
            Login = "teacher",
            Password = "new-password"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        var saved = Assert.Single(store.Items);
        Assert.Equal("new-password", saved.Password);
    }

    [Fact]
    public async Task Login_WhenApiRejectsCredentials_DoesNotSaveOrOverwrite()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync(default!, default!, default).ReturnsForAnyArgs(false);
        var store = new FakeCredentialsStore();
        store.Save("methodist", "right-password");

        var vm = new LoginViewModel(api, store)
        {
            Login = "methodist",
            Password = "wrong"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Неверный логин или пароль", vm.ErrorMessage);
        Assert.Equal("right-password", Assert.Single(store.Items).Password);
    }

    [Fact]
    public async Task Login_WhenApiRejectsCredentials_SetsError_AndDoesNotRaiseSuccess()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync(default!, default!, default).ReturnsForAnyArgs(false);

        var vm = new LoginViewModel(api, new FakeCredentialsStore());
        var raised = false;
        vm.OnLoginSuccess += _ => raised = true;

        vm.Login = "methodist";
        vm.Password = "wrong";

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Неверный логин или пароль", vm.ErrorMessage);
        Assert.False(raised);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Login_WhenServerHasNoRole_SetsError()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync(default!, default!, default).ReturnsForAnyArgs(true);
        api.CurrentUserRole.Returns((string?)null);

        var vm = new LoginViewModel(api, new FakeCredentialsStore())
        {
            Login = "user",
            Password = "secret"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Сервер не вернул роль пользователя", vm.ErrorMessage);
    }

    [Fact]
    public async Task Login_WhenServerIsUnreachable_SetsNetworkError()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync(default!, default!, default)
            .ThrowsAsyncForAnyArgs(new HttpRequestException("connection refused"));

        var vm = new LoginViewModel(api, new FakeCredentialsStore())
        {
            Login = "user",
            Password = "secret"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Не удалось подключиться к серверу", vm.ErrorMessage);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Login_WhenRequestTimesOut_SetsTimeoutError()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync(default!, default!, default)
            .ThrowsAsyncForAnyArgs(new TaskCanceledException());

        var vm = new LoginViewModel(api, new FakeCredentialsStore())
        {
            Login = "user",
            Password = "secret"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Сервер не отвечает. Попробуйте позже", vm.ErrorMessage);
    }

    [Fact]
    public void SelectSavedCredential_FillsLoginAndPassword_AndClosesList()
    {
        var store = new FakeCredentialsStore();
        store.Save("student", "qwerty");
        var vm = new LoginViewModel(Substitute.For<IApiClient>(), store);
        vm.OpenSavedCredentialsCommand.Execute(null);
        Assert.True(vm.IsSavedCredentialsOpen);

        vm.SelectSavedCredentialCommand.Execute(vm.SavedCredentials[0]);

        Assert.Equal("student", vm.Login);
        Assert.Equal("qwerty", vm.Password);
        Assert.Null(vm.ErrorMessage);
        Assert.False(vm.IsPasswordVisible);
        Assert.False(vm.IsSavedCredentialsOpen);
    }

    [Fact]
    public void DeleteSavedCredential_RemovesRecord_AndClosesEmptyList()
    {
        var store = new FakeCredentialsStore();
        store.Save("student", "qwerty");
        var vm = new LoginViewModel(Substitute.For<IApiClient>(), store);
        vm.OpenSavedCredentialsCommand.Execute(null);
        var credential = vm.SavedCredentials[0];

        vm.DeleteSavedCredentialCommand.Execute(credential);

        Assert.Empty(store.Items);
        Assert.Empty(vm.SavedCredentials);
        Assert.False(vm.HasSavedCredentials);
        Assert.False(vm.IsSavedCredentialsOpen);
    }

    [Fact]
    public void DeleteSavedCredential_KeepsOtherUsers()
    {
        var store = new FakeCredentialsStore();
        store.Save("student", "one");
        store.Save("teacher", "two");
        var vm = new LoginViewModel(Substitute.For<IApiClient>(), store);

        vm.DeleteSavedCredentialCommand.Execute(
            vm.SavedCredentials.First(c => c.Login == "student"));

        Assert.Equal("teacher", Assert.Single(store.Items).Login);
        Assert.Equal("teacher", Assert.Single(vm.SavedCredentials).Login);
    }

    [Fact]
    public void ToggleSavedCredentials_OpensAndClosesOnlyWhenHasRecords()
    {
        var store = new FakeCredentialsStore();
        var vm = new LoginViewModel(Substitute.For<IApiClient>(), store);

        vm.ToggleSavedCredentialsCommand.Execute(null);
        Assert.False(vm.IsSavedCredentialsOpen);

        store.Save("teacher", "secret");
        vm.ToggleSavedCredentialsCommand.Execute(null);
        Assert.True(vm.IsSavedCredentialsOpen);

        vm.ToggleSavedCredentialsCommand.Execute(null);
        Assert.False(vm.IsSavedCredentialsOpen);
    }

    [Fact]
    public void SlideCommands_WrapAround()
    {
        var vm = new LoginViewModel(Substitute.For<IApiClient>(), new FakeCredentialsStore());

        vm.PreviousSlideCommand.Execute(null);
        Assert.Equal(3, vm.SlideIndex);
        Assert.Equal("04 / 04", vm.SlideLabel);

        vm.NextSlideCommand.Execute(null);
        Assert.Equal(0, vm.SlideIndex);
        Assert.Equal("01 / 04", vm.SlideLabel);
    }

    [Fact]
    public void TogglePasswordVisibility_FlipsFlag()
    {
        var vm = new LoginViewModel(Substitute.For<IApiClient>(), new FakeCredentialsStore());

        vm.TogglePasswordVisibilityCommand.Execute(null);
        Assert.True(vm.IsPasswordVisible);

        vm.TogglePasswordVisibilityCommand.Execute(null);
        Assert.False(vm.IsPasswordVisible);
    }

    [Fact]
    public void OpenPublicSchedule_RaisesEvent()
    {
        var vm = new LoginViewModel(Substitute.For<IApiClient>(), new FakeCredentialsStore());
        var raised = false;
        vm.OnPublicScheduleRequested += () => raised = true;

        vm.OpenPublicScheduleCommand.Execute(null);

        Assert.True(raised);
    }

    /// <summary>Простое хранилище в памяти для изоляции тестов от профиля пользователя.</summary>
    private sealed class FakeCredentialsStore : ICredentialsStore
    {
        private readonly List<SavedCredential> _items = new();

        public List<SavedCredential> Items => _items;

        public IReadOnlyList<SavedCredential> Load() =>
            _items
                .OrderByDescending(c => c.LastUsedAt)
                .Select(c => new SavedCredential
                {
                    Login = c.Login,
                    Password = c.Password,
                    LastUsedAt = c.LastUsedAt
                })
                .ToList();

        public void Save(string login, string password)
        {
            var normalized = (login ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(normalized))
                return;

            var index = _items.FindIndex(c =>
                string.Equals(c.Login, normalized, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                _items[index].Password = password;
                _items[index].LastUsedAt = DateTime.UtcNow;
                return;
            }

            _items.Add(new SavedCredential
            {
                Login = normalized,
                Password = password,
                LastUsedAt = DateTime.UtcNow
            });
        }

        public void Delete(string login)
        {
            _items.RemoveAll(c =>
                string.Equals(c.Login, login, StringComparison.OrdinalIgnoreCase));
        }

        public void Clear() => _items.Clear();
    }
}
