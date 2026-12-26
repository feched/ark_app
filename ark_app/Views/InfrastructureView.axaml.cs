using Avalonia.Controls;

namespace ark_app.Views;

public partial class InfrastructureView : UserControl
{
    public InfrastructureView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Поля времени урока работают как маска: после автоматической подстановки
    /// двоеточия курсор остаётся в конце строки, чтобы следующая цифра
    /// дописывалась справа, а не вставлялась в середину значения.
    /// </summary>
    private void LessonTimeBox_OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox textBox || !textBox.IsFocused)
            return;

        var length = textBox.Text?.Length ?? 0;
        if (textBox.CaretIndex != length)
            textBox.CaretIndex = length;
    }
}
