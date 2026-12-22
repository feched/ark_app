using ark_app.Models;
using ark_app.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ark_app.Views;

public partial class WorkloadView : UserControl
{
    public WorkloadView()
    {
        InitializeComponent();
    }

    /// <summary>Выбор подсказки дисциплины из выпадающего списка (Popup).</summary>
    private void OnDisciplineSuggestionClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not WorkloadViewModel vm)
            return;

        if (sender is Button { DataContext: CurriculumItemDto discipline })
            vm.SelectDisciplineSuggestionCommand.Execute(discipline);
    }
}
