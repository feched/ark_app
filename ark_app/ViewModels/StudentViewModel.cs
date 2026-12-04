using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using ark_app.Models;
using ark_app.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

public partial class StudentViewModel : ObservableObject
{
    private readonly IApiClient _api;
    private readonly Func<Task>? _onExit;

    [ObservableProperty] private ObservableCollection<CorpusDto> _corpuses = new();
    [ObservableProperty] private CorpusDto? _selectedCorpus;

    [ObservableProperty] private ObservableCollection<GroupDto> _groups = new();
    [ObservableProperty] private GroupDto? _selectedGroup;

    [ObservableProperty] private ObservableCollection<ScheduleItemDto> _schedule = new();
    [ObservableProperty] private string _dateHeader = string.Empty;
    [ObservableProperty] private bool _isScheduleEmpty;

    private DateTime _currentDate;

    public StudentViewModel(IApiClient api, Func<Task>? onExit = null)
    {
        _api = api;
        _onExit = onExit;
        SetToday();
        _ = InitializeAsync();
    }

    private void SetToday()
    {
        // Московское время (UTC + 3).
        _currentDate = DateTime.UtcNow.AddHours(3).Date;
        UpdateDateHeader();
    }

    private async Task InitializeAsync()
    {
        try
        {
            var corpuses = await _api.GetCorpusesAsync();
            if (corpuses != null)
            {
                Corpuses = new ObservableCollection<CorpusDto>(corpuses);
                SelectedCorpus = Corpuses.FirstOrDefault();
            }

            var groups = await _api.GetGroupsAsync();
            if (groups != null)
            {
                Groups = new ObservableCollection<GroupDto>(groups);
                SelectedGroup = Groups.FirstOrDefault();
            }
        }
        catch
        {
            // Публичное расписание должно открываться даже при недоступном API.
        }
    }

    partial void OnSelectedGroupChanged(GroupDto? value) => _ = LoadScheduleAsync();

    partial void OnSelectedCorpusChanged(CorpusDto? value) => _ = LoadScheduleAsync();

    private void UpdateDateHeader()
    {
        var culture = new CultureInfo("ru-RU");
        var dayName = _currentDate.ToString("dddd", culture);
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

    [RelayCommand]
    private async Task ExitAsync()
    {
        if (_onExit != null)
            await _onExit();
    }

    private async Task LoadScheduleAsync()
    {
        if (SelectedGroup == null)
        {
            Schedule.Clear();
            IsScheduleEmpty = true;
            return;
        }

        try
        {
            var data = await _api.GetGroupScheduleAsync(SelectedGroup.Id);
            if (data is { Count: > 0 })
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
        catch
        {
            // Контроллер расписания появится в следующем модуле.
            Schedule.Clear();
            IsScheduleEmpty = true;
        }
    }
}
