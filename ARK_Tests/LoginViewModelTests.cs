using System.Net.Http;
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
        var vm = new LoginViewModel(api);

        Assert.True(vm.RememberMe);
        Assert.Equal(0, vm.SlideIndex);
        Assert.Equal("01 / 04", vm.SlideLabel);
        Assert.False(vm.IsLoading);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public async Task Login_WithEmptyFields_SetsValidationError_AndSkipsApi()
    {
        var api = Substitute.For<IApiClient>();
        var vm = new LoginViewModel(api);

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

        var vm = new LoginViewModel(api);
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
    public async Task Login_WhenApiRejectsCredentials_SetsError_AndDoesNotRaiseSuccess()
    {
        var api = Substitute.For<IApiClient>();
        api.LoginAsync(default!, default!, default).ReturnsForAnyArgs(false);

        var vm = new LoginViewModel(api);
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

        var vm = new LoginViewModel(api)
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

        var vm = new LoginViewModel(api)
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

        var vm = new LoginViewModel(api)
        {
            Login = "user",
            Password = "secret"
        };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Сервер не отвечает. Попробуйте позже", vm.ErrorMessage);
    }

    [Fact]
    public void SlideCommands_WrapAround()
    {
        var vm = new LoginViewModel(Substitute.For<IApiClient>());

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
        var vm = new LoginViewModel(Substitute.For<IApiClient>());

        vm.TogglePasswordVisibilityCommand.Execute(null);
        Assert.True(vm.IsPasswordVisible);

        vm.TogglePasswordVisibilityCommand.Execute(null);
        Assert.False(vm.IsPasswordVisible);
    }

    [Fact]
    public void OpenPublicSchedule_RaisesEvent()
    {
        var vm = new LoginViewModel(Substitute.For<IApiClient>());
        var raised = false;
        vm.OnPublicScheduleRequested += () => raised = true;

        vm.OpenPublicScheduleCommand.Execute(null);

        Assert.True(raised);
    }
}
