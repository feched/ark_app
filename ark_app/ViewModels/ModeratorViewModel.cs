using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ark_app.Services;

namespace ark_app.ViewModels;

public partial class ModeratorViewModel : ObservableObject
{
    public ApiClient _api { get; }

    [ObservableProperty] private object? _currentPage;
    [ObservableProperty] private bool _isPaneOpen = true;

    public ModeratorViewModel(ApiClient api)
    {
        _api = api;
        // По умолчанию открываем группы
        CurrentPage = new GroupsViewModel(_api);
    }

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    [RelayCommand]
    private void ShowGroups() => CurrentPage = new GroupsViewModel(_api);

    [RelayCommand]
    private void ShowDisciplines() => CurrentPage = new DisciplinesViewModel(_api);

    [RelayCommand]
    private void ShowCabinets() => CurrentPage = new CabinetsViewModel(_api);
}