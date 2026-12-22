using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>
/// Страница «Классные руководители» (M17): закрепление преподавателя за
/// группой в роли классного руководителя. Он ведёт у группы «Разговоры о
/// важном», а его часы по этой дисциплине считаются по расписанию.
/// </summary>
public partial class ClassTeachersViewModel : AdminPageViewModelBase
{
    private readonly IApiClient _api;

    [ObservableProperty] private ObservableCollection<ClassTeacherDto> _items = new();
    [ObservableProperty] private ClassTeacherDto? _selectedItem;
    [ObservableProperty] private ObservableCollection<TeacherDto> _teachers = new();
    [ObservableProperty] private TeacherDto? _selectedTeacher;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public bool HasSelectedItem => SelectedItem is not null;
    public bool CanAssign => SelectedItem is not null && SelectedTeacher is not null;
    public bool CanUnassign => SelectedItem?.HasTeacher == true;
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public string Summary => Items.Count == 0
        ? "Групп пока нет."
        : $"Групп: {Items.Count} · назначено классных руководителей: " +
          $"{Items.Count(i => i.HasTeacher)}";

    public ClassTeachersViewModel(IApiClient api)
    {
        _api = api;
        _ = LoadAsync();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var selectedGroupId = SelectedItem?.GroupId;
            var items = await _api.GetClassTeachersAsync() ?? new List<ClassTeacherDto>();
            var teachers = await _api.GetTeachersAsync() ?? new List<TeacherDto>();

            Items = new ObservableCollection<ClassTeacherDto>(items);
            Teachers = new ObservableCollection<TeacherDto>(teachers);
            SelectedItem = Items.FirstOrDefault(i => i.GroupId == selectedGroupId)
                           ?? Items.FirstOrDefault();
        }
        catch
        {
            ErrorMessage = "Не удалось загрузить классных руководителей.";
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(CanUnassign));
        }
    }

    partial void OnSelectedItemChanged(ClassTeacherDto? value)
    {
        OnPropertyChanged(nameof(HasSelectedItem));
        OnPropertyChanged(nameof(CanAssign));
        OnPropertyChanged(nameof(CanUnassign));
        StatusMessage = string.Empty;

        if (value?.TeacherId is int teacherId)
            SelectedTeacher = Teachers.FirstOrDefault(t => t.Id == teacherId);
        else
            SelectedTeacher = null;
    }

    partial void OnSelectedTeacherChanged(TeacherDto? value) =>
        OnPropertyChanged(nameof(CanAssign));

    partial void OnStatusMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasStatus));

    [RelayCommand]
    private async Task AssignAsync()
    {
        if (SelectedItem is null || SelectedTeacher is null)
        {
            ErrorMessage = "Выберите группу и преподавателя.";
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = string.Empty;
        try
        {
            var groupId = SelectedItem.GroupId;
            var result = await _api.AssignClassTeacherAsync(groupId, SelectedTeacher.Id);
            if (!result.Success)
            {
                ErrorMessage = result.Error ?? "Не удалось назначить классного руководителя.";
                return;
            }

            await LoadAsync();
            SelectedItem = Items.FirstOrDefault(i => i.GroupId == groupId) ?? SelectedItem;
            StatusMessage = "Классный руководитель назначен.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UnassignAsync()
    {
        if (SelectedItem is null)
        {
            ErrorMessage = "Выберите группу.";
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = string.Empty;
        try
        {
            var groupId = SelectedItem.GroupId;
            var result = await _api.UnassignClassTeacherAsync(groupId);
            if (!result.Success)
            {
                ErrorMessage = result.Error ?? "Не удалось снять классного руководителя.";
                return;
            }

            await LoadAsync();
            SelectedItem = Items.FirstOrDefault(i => i.GroupId == groupId) ?? SelectedItem;
            StatusMessage = "Классный руководитель снят.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
