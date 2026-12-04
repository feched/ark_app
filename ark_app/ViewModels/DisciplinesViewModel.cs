using System.Collections.ObjectModel;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using ARK_Domain.Entities;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

public partial class DisciplinesViewModel : ObservableObject
{
    private readonly IApiClient _api;

    [ObservableProperty] private ObservableCollection<DisciplineDto> _disciplines = new();
    [ObservableProperty] private string _newName = string.Empty;

    public DisciplinesViewModel(IApiClient api)
    {
        _api = api;
        _ = LoadAsync();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        var data = await _api.GetDisciplinesAsync();
        if (data != null)
        {
            Disciplines.Clear();
            foreach (var item in data) Disciplines.Add(item);
        }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(NewName)) return;
        if (await _api.CreateDisciplineAsync(NewName))
        {
            NewName = string.Empty;
            await LoadAsync();
        }
    }
}