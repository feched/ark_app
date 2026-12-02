using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using ARK_Domain.Entities;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

public partial class StudentViewModel : ObservableObject
{
    private readonly ApiClient _api;

    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private CorpusDto? _selectedCorpus;

    [ObservableProperty] private ObservableCollection<GroupDto> _groups = new();
    [ObservableProperty] private GroupDto? _selectedGroup;

    [ObservableProperty] private ObservableCollection<ScheduleItemDto> _schedule = new();
    [ObservableProperty] private string _dateHeader = string.Empty;
    [ObservableProperty] private bool _isScheduleEmpty;

    // Текущая выбранная дата (по умолчанию - сегодня по Москве)
    private DateTime _currentDate;

    public StudentViewModel(ApiClient api)
    {
        _api = api;
        SetToday(); // Инициализируем дату
        _ = InitializeAsync();
    }

    private void SetToday()
    {
        // Получаем время по Москве (UTC + 3 часа)
        _currentDate = DateTime.UtcNow.AddHours(3).Date;
        UpdateDateHeader();
    }

    private async Task InitializeAsync()
    {
        var corpuses = await _api.GetCorpusesAsync();
        if (corpuses != null)
        {
            Corpuses = new ObservableCollection<CorpusDto>(corpuses);
            SelectedCorpus = Corpuses.FirstOrDefault();
        }
    }

    // Метод для форматирования заголовка ("Расписание на пятницу 06.11.2026 года")
    private void UpdateDateHeader()
    {
        // Получаем название дня недели на русском
        var culture = new CultureInfo("ru-RU");
        var dayName = _currentDate.ToString("dddd", culture);

        // Делаем первую букву заглавной
        dayName = char.ToUpper(dayName[0]) + dayName.Substring(1);

        DateHeader = $"Расписание на {dayName.ToLower()} {_currentDate:dd.MM.yyyy} года";
    }

    [RelayCommand]
    private void PreviousDay()
    {
        _currentDate = _currentDate.AddDays(-1);
        UpdateDateHeader();
        _ = LoadScheduleAsync();
    }

    [RelayCommand]
    private void NextDay()
    {
        _currentDate = _currentDate.AddDays(1);
        UpdateDateHeader();
        _ = LoadScheduleAsync();
    }

    private async Task LoadScheduleAsync()
    {
        // Если не выбрана группа, пока не загружаем
        if (SelectedGroup == null) return;

        // Временно используем наш метод-заглушку из API
        var data = await _api.GetGroupScheduleAsync(SelectedGroup.Id);

        if (data != null && data.Count > 0)
        {
            Schedule = new ObservableCollection<ScheduleItemDto>(data);
            IsScheduleEmpty = false;
        }
        else
        {
            Schedule.Clear();
            IsScheduleEmpty = true;
        }
    }
}