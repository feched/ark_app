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

        if (e.Key == Key.Escape && vm.IsEditorOpen)
        {
            vm.CancelCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Enter сохраняет открытую форму урока, если фокус не в выпадающем списке.
        if (e.Key == Key.Enter && vm.IsEditorOpen && !vm.IsSaving)
        {
            vm.SaveCommand.Execute(null);
            e.Handled = true;
        }
    }
}
