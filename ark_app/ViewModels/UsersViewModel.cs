using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>Управление учётными записями. Только для администратора.</summary>
public partial class UsersViewModel : AdminPageViewModelBase
{
    private readonly IApiClient _api;

    [ObservableProperty] private ObservableCollection<UserDto> _users = new();
    [ObservableProperty] private ObservableCollection<UserDto> _selectedUsers = new();
    [ObservableProperty] private ObservableCollection<RoleDto> _roles = new();
    [ObservableProperty] private UserDto? _selectedUser;

    [ObservableProperty] private bool _isEditorOpen;
    [ObservableProperty] private string _editorTitle = "Новый пользователь";
    [ObservableProperty] private int? _editingUserId;
    [ObservableProperty] private string _login = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _lastName = string.Empty;
    [ObservableProperty] private string _firstName = string.Empty;
    [ObservableProperty] private string _patronymic = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private RoleDto? _selectedRole;

    public UsersViewModel(IApiClient api)
    {
        _api = api;
        SelectedUsers.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSelectedUsers));
        _ = LoadAsync();
    }

    public bool HasSelectedUsers => SelectedUsers.Count > 0;

    public string PasswordHint => EditingUserId.HasValue
        ? "Оставьте пустым, чтобы не менять"
        : "Пароль обязателен";

    partial void OnEditingUserIdChanged(int? value) => OnPropertyChanged(nameof(PasswordHint));

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            ErrorMessage = null;

            // При старте приложения клиент и API поднимаются одновременно:
            // первый запрос может не успеть. Делаем одну повторную попытку.
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    var roles = await _api.GetRolesAsync();
                    var users = await _api.GetUsersAsync();

                    if (roles is null || users is null)
                    {
                        ErrorMessage = "Не удалось загрузить список пользователей. Нажмите «Обновить».";
                        return;
                    }

                    Roles.Clear();
                    foreach (var role in roles)
                        Roles.Add(role);

                    Users.Clear();
                    foreach (var user in users)
                        Users.Add(user);

                    SelectedUser = null;
                    return;
                }
                catch when (attempt == 0)
                {
                    await Task.Delay(800);
                }
                catch
                {
                    ErrorMessage = "Не удалось загрузить список пользователей. Нажмите «Обновить».";
                    return;
                }
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Add()
    {
        ErrorMessage = null;
        EditingUserId = null;
        EditorTitle = "Новый пользователь";
        Login = string.Empty;
        Password = string.Empty;
        LastName = string.Empty;
        FirstName = string.Empty;
        Patronymic = string.Empty;
        Email = string.Empty;
        SelectedRole = Roles.FirstOrDefault();
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void Edit()
    {
        if (SelectedUser is null)
            return;

        ErrorMessage = null;
        EditingUserId = SelectedUser.Id;
        EditorTitle = "Редактирование пользователя";
        Login = SelectedUser.Login;
        Password = string.Empty;
        LastName = SelectedUser.LastName;
        FirstName = SelectedUser.FirstName;
        Patronymic = SelectedUser.Patronymic ?? string.Empty;
        Email = SelectedUser.Email ?? string.Empty;
        SelectedRole = Roles.FirstOrDefault(r => r.Id == SelectedUser.RoleId);
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditorOpen = false;
        ErrorMessage = null;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Login) ||
            string.IsNullOrWhiteSpace(LastName) ||
            string.IsNullOrWhiteSpace(FirstName) ||
            SelectedRole is null)
        {
            ErrorMessage = "Заполните логин, фамилию, имя и роль";
            return;
        }

        if (!EditingUserId.HasValue && string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Для нового пользователя нужен пароль";
            return;
        }

        IsBusy = true;
        try
        {
            ApiResult result;

            if (EditingUserId.HasValue)
            {
                result = await _api.UpdateUserAsync(EditingUserId.Value, new UpdateUserRequest
                {
                    Login = Login.Trim(),
                    Password = string.IsNullOrWhiteSpace(Password) ? null : Password,
                    LastName = LastName.Trim(),
                    FirstName = FirstName.Trim(),
                    Patronymic = Normalize(Patronymic),
                    Email = Normalize(Email),
                    RoleId = SelectedRole.Id
                });
            }
            else
            {
                result = await _api.CreateUserAsync(new CreateUserRequest
                {
                    Login = Login.Trim(),
                    Password = Password,
                    LastName = LastName.Trim(),
                    FirstName = FirstName.Trim(),
                    Patronymic = Normalize(Patronymic),
                    Email = Normalize(Email),
                    RoleId = SelectedRole.Id
                });
            }

            if (!result.Success)
            {
                ErrorMessage = result.Error;
                return;
            }

            IsEditorOpen = false;
            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var targets = SelectedUsers.Count > 0
            ? SelectedUsers.ToList()
            : SelectedUser is null
                ? new List<UserDto>()
                : new List<UserDto> { SelectedUser };

        if (targets.Count == 0)
            return;

        if (targets.Count > 1)
        {
            await RequestDeleteManyAsync(
                "Пользователи",
                targets.Select(user => $"{user.FullName} ({user.Login})").ToList(),
                () => DeleteManyAsync(
                    targets.Select(user => (user.Id, user.FullName)).ToList(),
                    id => _api.DeleteAsync("users", id, cascade: true),
                    LoadAsync));
            return;
        }

        var selected = targets[0];
        await RequestDeleteAsync(
            "Пользователь",
            $"{selected.FullName} ({selected.Login})",
            () => _api.GetDependenciesAsync("users", selected.Id),
            async () =>
            {
                var result = await _api.DeleteAsync("users", selected.Id, cascade: true);
                if (result.Success)
                    await LoadAsync();
                return result.Success;
            });
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
