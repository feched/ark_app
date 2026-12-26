using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ark_app.ViewModels;

namespace ark_app.Views;

public partial class StudentView : UserControl
{
    public StudentView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is StudentViewModel viewModel)
            viewModel.SaveFileAsync = SavePdfWithPickerAsync;
    }

    /// <summary>
    /// Правка 5: сохранение PDF через системный диалог Avalonia StorageProvider.
    /// Возвращает true, если файл записан; false — пользователь отменил выбор.
    /// </summary>
    private async Task<bool> SavePdfWithPickerAsync(byte[] content, string suggestedFileName)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return false;

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Сохранить расписание в PDF",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "pdf",
            ShowOverwritePrompt = true,
            FileTypeChoices = new[]
            {
                new FilePickerFileType("PDF-документ")
                {
                    Patterns = new[] { "*.pdf" },
                    MimeTypes = new[] { "application/pdf" }
                }
            }
        });

        if (file is null)
            return false;

        await using var stream = await file.OpenWriteAsync();
        await stream.WriteAsync(content, 0, content.Length);
        await stream.FlushAsync();
        return true;
    }
}
