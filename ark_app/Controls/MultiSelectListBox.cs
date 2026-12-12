using System;
using System.Collections;
using Avalonia;
using Avalonia.Controls;

namespace ark_app.Controls;

/// <summary>
/// ListBox с тем же поведением, что и <see cref="MultiSelectDataGrid"/>:
/// все выделенные элементы попадают в привязанную коллекцию ViewModel.
/// </summary>
public class MultiSelectListBox : ListBox
{
    /// <summary>
    /// Avalonia ищет тему по типу контрола. Производный класс без этой
    /// подсказки остаётся без шаблона и рисуется пустым.
    /// </summary>
    protected override Type StyleKeyOverride => typeof(ListBox);

    public static readonly StyledProperty<IList?> SelectedItemsListProperty =
        AvaloniaProperty.Register<MultiSelectListBox, IList?>(nameof(SelectedItemsList));

    public IList? SelectedItemsList
    {
        get => GetValue(SelectedItemsListProperty);
        set => SetValue(SelectedItemsListProperty, value);
    }

    public MultiSelectListBox()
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
