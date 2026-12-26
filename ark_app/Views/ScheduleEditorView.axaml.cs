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

        if (e.Key == Key.Escape)
        {
            // Модалки закрываются в порядке, обратном их наложению.
            if (vm.IsDeleteConfirmOpen)
            {
                vm.CancelDeleteLessonCommand.Execute(null);
                e.Handled = true;
                return;
            }

            if (vm.IsPracticeDialogOpen)
            {
                vm.CancelPracticeDialogCommand.Execute(null);
                e.Handled = true;
                return;
            }

            if (vm.IsExamDialogOpen)
            {
                vm.CancelExamDialogCommand.Execute(null);
                e.Handled = true;
                return;
            }

            if (vm.IsPasteConfirmOpen)
            {
                vm.CancelPasteCommand.Execute(null);
                e.Handled = true;
                return;
            }

            if (vm.IsGeneratorOpen)
            {
                vm.CancelGeneratorCommand.Execute(null);
                e.Handled = true;
                return;
            }

            if (vm.IsReplacementDialogOpen)
            {
                vm.CancelReplacementDialogCommand.Execute(null);
                e.Handled = true;
                return;
            }

            if (vm.IsEditorOpen)
            {
                vm.CancelCommand.Execute(null);
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Enter)
        {
            // Enter в выпадающем списке выбирает пункт, а не подтверждает форму.
            if (e.Source is ComboBox or ComboBoxItem)
                return;

            if (vm.IsDeleteConfirmOpen)
            {
                if (!vm.IsSaving)
                {
                    vm.ConfirmDeleteLessonCommand.Execute(null);
                    e.Handled = true;
                }

                return;
            }

            if (vm.IsPracticeDialogOpen)
            {
                if (!vm.IsSaving)
                {
                    vm.ConfirmPracticeCommand.Execute(null);
                    e.Handled = true;
                }

                return;
            }

            if (vm.IsExamDialogOpen)
            {
                if (!vm.IsSaving)
                {
                    vm.ConfirmExamCommand.Execute(null);
                    e.Handled = true;
                }

                return;
            }

            if (vm.IsPasteConfirmOpen)
            {
                if (!vm.IsSaving)
                {
                    vm.ConfirmPasteCommand.Execute(null);
                    e.Handled = true;
                }

                return;
            }

            if (vm.IsGeneratorOpen)
            {
                if (vm.HasDraftPreview)
                {
                    if (!vm.IsSavingDraft)
                    {
                        vm.SaveDraftCommand.Execute(null);
                        e.Handled = true;
                    }
                }
                else if (!vm.IsGenerating)
                {
                    vm.GenerateDraftCommand.Execute(null);
                    e.Handled = true;
                    return;
                }

                return;
            }

            if (vm.IsReplacementDialogOpen)
            {
                if (!vm.IsSaving)
                {
                    vm.ConfirmReplacementCommand.Execute(null);
                    e.Handled = true;
                }

                return;
            }

            // Enter сохраняет открытую форму урока.
            if (vm.IsEditorOpen && !vm.IsSaving)
            {
                vm.SaveCommand.Execute(null);
                e.Handled = true;
            }
        }
    }
}
