using System.Collections.ObjectModel;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using ARK_Domain.Entities;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Linq;

namespace ark_app.ViewModels;

public partial class GroupsViewModel : ObservableObject
{
    private readonly IApiClient _api;

    [ObservableProperty] private ObservableCollection<GroupDto> _groups = new();
    [ObservableProperty] private string _newGroupNumber = string.Empty;

    // Списки для ComboBox
    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private ObservableCollection<CourseDto> _courses = new();
    [ObservableProperty] private ObservableCollection<SpecializationDto> _specializations = new();

    // Выбранные значения
    [ObservableProperty] private CorpusDto? _selectedCorpus;
    [ObservableProperty] private CourseDto? _selectedCourse;
    [ObservableProperty] private SpecializationDto? _selectedSpecialization;

    public GroupsViewModel(IApiClient api)
    {
        _api = api;
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        await LoadLookupsAsync();
        await RefreshAllAsync();
    }

    // Метод для загрузки справочников (теперь он очищает и заполняет заново)
    private async Task LoadLookupsAsync()
    {
        // Запоминаем, что было выбрано, чтобы не сбить выбор пользователя
        var oldCorpusId = SelectedCorpus?.Id;
        var oldCourseId = SelectedCourse?.Id;
        var oldSpecId = SelectedSpecialization?.Id;

        var corpuses = await _api.GetCorpusesAsync();
        if (corpuses != null)
        {
            Corpuses.Clear();
            foreach (var c in corpuses) Corpuses.Add(c);
        }

        var courses = await _api.GetCoursesAsync();
        if (courses != null)
        {
            Courses.Clear();
            foreach (var c in courses) Courses.Add(c);
        }

        var specs = await _api.GetSpecializationsAsync();
        if (specs != null)
        {
            Specializations.Clear();
            foreach (var s in specs) Specializations.Add(s);
        }

        // Восстанавливаем выбор (если элемент еще существует), либо ставим первый по списку
        SelectedCorpus = Corpuses.FirstOrDefault(x => x.Id == oldCorpusId) ?? Corpuses.FirstOrDefault();
        SelectedCourse = Courses.FirstOrDefault(x => x.Id == oldCourseId) ?? Courses.FirstOrDefault();
        SelectedSpecialization = Specializations.FirstOrDefault(x => x.Id == oldSpecId) ?? Specializations.FirstOrDefault();
    }

    [RelayCommand]
    private async Task RefreshAllAsync()
    {
        System.Diagnostics.Debug.WriteLine("--- ОБНОВЛЕНИЕ ВСЕХ ДАННЫХ ---");

        // Сначала обновляем справочники (специальности, курсы, корпуса)
        await LoadLookupsAsync();

        // Затем обновляем таблицу с группами
        var data = await _api.GetGroupsAsync();
        if (data != null)
        {
            Groups.Clear();
            foreach (var item in data) Groups.Add(item);
        }
    }

    [RelayCommand] // <--- ОБЯЗАТЕЛЬНО ДОЛЖНО БЫТЬ ЗДЕСЬ
    private async Task CreateGroupAsync()
    {
        // Добавим вывод в консоль, чтобы понять, нажимается ли кнопка вообще
        System.Diagnostics.Debug.WriteLine("--- НАЖАТА КНОПКА ДОБАВИТЬ ---");

        if (string.IsNullOrWhiteSpace(NewGroupNumber) ||
            SelectedCorpus == null ||
            SelectedCourse == null ||
            SelectedSpecialization == null)
        {
            System.Diagnostics.Debug.WriteLine("ОШИБКА: Не все поля заполнены (номер группы или комбобоксы пустые)");
            return;
        }

        System.Diagnostics.Debug.WriteLine($"Попытка создать группу: {NewGroupNumber}");

        bool success = await _api.CreateGroupAsync(
            NewGroupNumber,
            SelectedCorpus.Id,
            SelectedSpecialization.Id,
            SelectedCourse.Id);

        if (success)
        {
            System.Diagnostics.Debug.WriteLine("УСПЕХ! Группа создана.");
            NewGroupNumber = string.Empty;
            await RefreshAllAsync();
        }
        else
        {
            System.Diagnostics.Debug.WriteLine("ОШИБКА: Сервер вернул отказ.");
        }
    }
}