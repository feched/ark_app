using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ark_app.Models;
using ark_app.ViewModels;

namespace ark_app.Views;

public partial class CurriculaView : UserControl
{
    private static readonly IBrush UnrecognizedRowBrush =
        new SolidColorBrush(Color.Parse("#FDECEC"));

    private static readonly IBrush UnrecognizedTextBrush =
        new SolidColorBrush(Color.Parse("#B03A2E"));

    public CurriculaView()
    {
        InitializeComponent();
    }

    private async void OnImportClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not CurriculaViewModel viewModel)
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

            await using var stream = await file.OpenReadAsync();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);

            await viewModel.ImportFromExcelAsync(file.Name, buffer.ToArray());
        }
        catch (Exception ex)
        {
            viewModel.ErrorMessage = $"Не удалось открыть файл Excel: {ex.Message}";
        }
    }

    private void OnImportGridLoadingRow(object? sender, DataGridRowEventArgs e)
    {
        var recognized = e.Row.DataContext is CurriculumImportRowDto row && row.IsRecognized;
        e.Row.Background = recognized ? Brushes.Transparent : UnrecognizedRowBrush;
        e.Row.Foreground = recognized ? null : UnrecognizedTextBrush;
    }
}
