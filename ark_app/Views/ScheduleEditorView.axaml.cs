using ark_app.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace ark_app.Views;

public partial class ScheduleEditorView : UserControl
{
    public ScheduleEditorView()
    {
        InitializeComponent();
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
