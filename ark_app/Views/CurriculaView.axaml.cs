using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ark_app.ViewModels;

namespace ark_app.Views;

public partial class CurriculaView : UserControl
{
    private static readonly IBrush UnrecognizedRowBrush =
        new SolidColorBrush(Color.Parse("#FDECEC"));

    private static readonly IBrush UnrecognizedTextBrush =
        new SolidColorBrush(Color.Parse("#B03A2E"));

    private static readonly IBrush EditedRowBrush =
        new SolidColorBrush(Color.Parse("#FFF6E8"));

    private static readonly IBrush EditedTextBrush =
        new SolidColorBrush(Color.Parse("#8A4B08"));

    private static readonly IBrush ExcludedRowBrush =
        new SolidColorBrush(Color.Parse("#F2F4F7"));

    private static readonly IBrush ExcludedTextBrush =
        new SolidColorBrush(Color.Parse("#667085"));

    private readonly Dictionary<CurriculumImportRowEditor, DataGridRow> _importRows = new();

    public CurriculaView()
    {
        InitializeComponent();
    }

    private async void OnImportClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not CurriculaViewModel viewModel)
            return;

        // Повторный запуск импорта во время уже идущего процесса запрещён.
        if (viewModel.IsImporting)
            return;

        if (viewModel.SelectedCurriculum is null)
        {
            viewModel.ErrorMessage = "Сначала выберите учебный план для импорта";
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;

        try
        {
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Выберите учебный план Excel",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Книга Excel")
                    {
                        Patterns = new[] { "*.xlsx" },
                        MimeTypes = new[]
                        {
                            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                        }
                    }
                }
            });

            var file = files.FirstOrDefault();
            if (file is null)
                return;

            // Чтение потока выполняет ViewModel внутри общего индикатора этапов,
            // чтобы на экране сразу появлялся прогресс импорта.
            await viewModel.ImportFromExcelAsync(file.Name, async () =>
            {
                await using var stream = await file.OpenReadAsync();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer);
                return buffer.ToArray();
            });
        }
        catch (Exception ex)
        {
            viewModel.ErrorMessage = $"Не удалось открыть файл Excel: {ex.Message}";
        }
    }

    private void OnImportGridLoadingRow(object? sender, DataGridRowEventArgs e)
    {
        if (e.Row.DataContext is not CurriculumImportRowEditor row)
            return;

        _importRows[row] = e.Row;
        row.PropertyChanged -= OnImportRowPropertyChanged;
        row.PropertyChanged += OnImportRowPropertyChanged;

        ApplyImportRowStyle(e.Row, row);
    }

    private void OnImportGridUnloadingRow(object? sender, DataGridRowEventArgs e)
    {
        if (e.Row.DataContext is not CurriculumImportRowEditor row)
            return;

        row.PropertyChanged -= OnImportRowPropertyChanged;
        _importRows.Remove(row);
    }

    private void OnImportRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is CurriculumImportRowEditor row &&
            _importRows.TryGetValue(row, out var container))
        {
            ApplyImportRowStyle(container, row);
        }
    }

    private static void ApplyImportRowStyle(DataGridRow container, CurriculumImportRowEditor row)
    {
        // Ошибки парсера показываем красным, пока строку не включили в импорт вручную.
        if (!row.Include && !row.WasRecognized)
        {
            container.Background = UnrecognizedRowBrush;
            container.Foreground = UnrecognizedTextBrush;
            return;
        }

        if (!row.Include)
        {
            container.Background = ExcludedRowBrush;
            container.Foreground = ExcludedTextBrush;
            return;
        }

        if (!row.IsValid)
        {
            container.Background = UnrecognizedRowBrush;
            container.Foreground = UnrecognizedTextBrush;
            return;
        }

        // Сумма семестров и видов нагрузки не сходится с итогом Excel.
        if (row.HasConvergenceWarning)
        {
            container.Background = UnrecognizedRowBrush;
            container.Foreground = UnrecognizedTextBrush;
            return;
        }

        if (!row.WasRecognized)
        {
            container.Background = EditedRowBrush;
            container.Foreground = EditedTextBrush;
            return;
        }

        container.Background = Brushes.Transparent;
        container.Foreground = null;
    }
}
