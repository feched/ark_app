using ark_app.Models;
using ark_app.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ark_app.Views;

public partial class ScheduleEditorView : UserControl
{
    public ScheduleEditorView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Клик по подсказке дисциплины. Обработчик в code-behind надёжнее
    /// привязки команды: содержимое Popup живёт в отдельном визуальном дереве.
    /// </summary>
    private void OnDisciplineSuggestionClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ScheduleEditorViewModel vm)
            return;

        if (sender is Button { DataContext: DisciplineDto discipline })
            vm.SelectDisciplineSuggestionCommand.Execute(discipline);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ScheduleEditorViewModel vm)
            return;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            // Не перехватываем копирование текста в полях ввода.
            var isTextInput = e.Source is TextBox or AutoCompleteBox or NumericUpDown;
            if (!isTextInput)
            {
                if (e.Key == Key.C)
                {
                    vm.CopySelectedCommand.Execute(null);
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.V)
                {
                    vm.PasteSelectedCommand.Execute(null);
                    e.Handled = true;
                    return;
                }
            }
        }

        if (e.Key == Key.Escape && vm.IsDeleteConfirmOpen)
        {
            vm.CancelDeleteLessonCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && vm.IsPasteConfirmOpen)
        {
            vm.CancelPasteCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && vm.IsEditorOpen)
        {
            vm.CancelCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Enter сохраняет открытую форму урока, если фокус не в выпадающем списке.
        if (e.Key == Key.Enter && vm.IsEditorOpen && !vm.IsSaving &&
            !vm.IsDeleteConfirmOpen && !vm.IsPasteConfirmOpen)
        {
            vm.SaveCommand.Execute(null);
            e.Handled = true;
        }
    }
}
