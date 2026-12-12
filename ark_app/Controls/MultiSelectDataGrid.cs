using System;
using System.Collections;
using Avalonia;
using Avalonia.Controls;

namespace ark_app.Controls;

/// <summary>
/// DataGrid, который умеет отдавать все выделенные строки в коллекцию
/// ViewModel. Штатное свойство <c>SelectedItems</c> доступно только для
/// чтения, поэтому его нельзя привязать напрямую.
/// </summary>
public class MultiSelectDataGrid : DataGrid
{
    /// <summary>
    /// Avalonia ищет ControlTheme по типу контрола. Без этого производный
    /// класс не получает тему DataGrid и рисуется пустым (ни заголовков,
    /// ни строк), поэтому явно сообщаем, что стиль нужно брать у DataGrid.
    /// </summary>
    protected override Type StyleKeyOverride => typeof(DataGrid);

    public static readonly StyledProperty<IList?> SelectedItemsListProperty =
        AvaloniaProperty.Register<MultiSelectDataGrid, IList?>(nameof(SelectedItemsList));

    public IList? SelectedItemsList
    {
        get => GetValue(SelectedItemsListProperty);
        set => SetValue(SelectedItemsListProperty, value);
    }

    public MultiSelectDataGrid()
    {
        SelectionChanged += (_, _) => SyncSelectedItems();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SelectedItemsListProperty)
            SyncSelectedItems();
    }

    private void SyncSelectedItems()
    {
        if (SelectedItemsList is not { } target)
            return;

        target.Clear();
        if (SelectedItems is not { } selected)
            return;

        foreach (var item in selected)
            target.Add(item);
    }
}
