using System;
using System.Threading.Tasks;
using ark_app.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ark_app.ViewModels;

/// <summary>
/// Общая логика административных страниц: показ ошибки и модальное
/// подтверждение каскадного удаления после проверки зависимостей.
/// </summary>
public partial class AdminPageViewModelBase : ObservableObject
{
    [ObservableProperty] private bool _isDeleteOpen;
    [ObservableProperty] private string _deleteTitle = string.Empty;
    [ObservableProperty] private string _deleteMessage = string.Empty;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isBusy;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    private Func<Task<bool>>? _pendingDelete;

    /// <summary>
    /// Проверяет зависимости. Если их нет — удаляет сразу, иначе открывает
    /// модальное окно с названием сущности и количеством связанных записей.
    /// </summary>
    protected async Task RequestDeleteAsync(
        string entityTitle,
        string entityName,
        Func<Task<DependencyInfo?>> loadDependencies,
        Func<Task<bool>> delete)
    {
        ErrorMessage = null;

        var dependencies = await loadDependencies();
        if (dependencies is null)
        {
            ErrorMessage = "Не удалось проверить связанные записи";
            return;
        }

        if (dependencies.Count == 0)
        {
            await ExecuteDeleteAsync(delete);
            return;
        }

        DeleteTitle = $"Удалить: {entityTitle}";
        DeleteMessage =
            $"{entityName}\n\n" +
            $"Связанные записи: {dependencies.Count} ({dependencies.Details}).\n" +
            "При удалении они также будут удалены.";
        _pendingDelete = delete;
        IsDeleteOpen = true;
    }

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        var action = _pendingDelete;
        CloseDelete();
        if (action is not null)
            await ExecuteDeleteAsync(action);
    }

    [RelayCommand]
    private void CancelDelete() => CloseDelete();

    private void CloseDelete()
    {
        IsDeleteOpen = false;
        _pendingDelete = null;
        DeleteTitle = string.Empty;
        DeleteMessage = string.Empty;
    }

    private async Task ExecuteDeleteAsync(Func<Task<bool>> delete)
    {
        IsBusy = true;
        try
        {
            if (!await delete())
                ErrorMessage = "Не удалось удалить запись. Попробуйте ещё раз.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
