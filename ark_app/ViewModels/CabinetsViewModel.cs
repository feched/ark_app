using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ark_app.Models;
using ark_app.Services;
using ARK_Domain.Entities;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

public partial class CabinetsViewModel : ObservableObject
{
    private readonly IApiClient _api;

    [ObservableProperty] private ObservableCollection<CabinetDto> _cabinets = new();
    [ObservableProperty] private string _newNumCab = string.Empty;

    public CabinetsViewModel(IApiClient api)
    {
        _api = api;
        _ = LoadAsync();
    }

    partial void OnNewNumCabChanged(string value)
    {
        // В номере кабинета допускаются буквы, цифры и разделители («2-4», «204а»).
        var sanitized = CabinetNumberInput.Sanitize(value);
        if (!string.Equals(sanitized, value, System.StringComparison.Ordinal))
            NewNumCab = sanitized;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        var data = await _api.GetCabinetsAsync();
        if (data != null)
        {
            Cabinets.Clear();
            foreach (var item in data) Cabinets.Add(item);
        }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(NewNumCab)) return;
        if (await _api.CreateCabinetAsync(NewNumCab))
        {
            NewNumCab = string.Empty;
            await LoadAsync();
        }
    }
}