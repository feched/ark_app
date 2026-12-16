using System;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>
    /// Подтверждение удаления сразу нескольких записей. В отличие от
    /// одиночного удаления здесь не запрашиваются зависимости по каждой
    /// строке: удаление всегда каскадное, а в окне показывается количество
    /// выбранных записей и их названия.
    /// </summary>
    protected async Task RequestDeleteManyAsync(
        string entityTitle,
        IReadOnlyList<string> names,
        Func<Task<bool>> delete)
    {
        ErrorMessage = null;

        if (names.Count == 0)
        {
            ErrorMessage = "Отметьте хотя бы одну запись для удаления.";
            return;
        }

        var preview = string.Join("\n", names.Take(10));
        if (names.Count > 10)
            preview += $"\n… и ещё {names.Count - 10}";

        DeleteTitle = $"Удалить: {entityTitle}";
        DeleteMessage =
            $"Выбрано записей: {names.Count}.\n\n{preview}\n\n" +
            "Связанные записи также будут удалены.";
        _pendingDelete = delete;
        IsDeleteOpen = true;
    }

    /// <summary>
    /// Последовательно удаляет набор записей и собирает ошибки по каждой
    /// из них, чтобы одна неудачная запись не прерывала удаление остальных.
    /// </summary>
    protected async Task<bool> DeleteManyAsync(
        IReadOnlyList<(int Id, string Name)> targets,
        Func<int, Task<ApiResult>> delete,
        Func<Task>? reload = null)
    {
        var failures = new List<string>();

        foreach (var target in targets)
        {
            var result = await delete(target.Id);
            if (!result.Success)
                failures.Add($"{target.Name}: {result.Error}");
        }

        if (reload is not null)
            await reload();

        if (failures.Count == 0)
            return true;

        ErrorMessage =
            $"Не удалось удалить {failures.Count} из {targets.Count}:\n" +
            string.Join("\n", failures);
        return false;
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
            if (!await delete() && string.IsNullOrWhiteSpace(ErrorMessage))
                ErrorMessage = "Не удалось удалить запись. Попробуйте ещё раз.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
