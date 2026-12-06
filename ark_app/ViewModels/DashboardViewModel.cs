using CommunityToolkit.Mvvm.ComponentModel;

namespace ark_app.ViewModels;

public sealed class DashboardViewModel : ObservableObject
{
    public string Title { get; }
    public string Subtitle { get; }
    public string RoleLabel { get; }
    public string RoleDescription { get; }

    public DashboardViewModel(string role)
    {
        (RoleLabel, RoleDescription) = role switch
        {
            "Admin" => ("Администратор", "Полный доступ к справочникам, пользователям и ролям системы."),
            "Teacher" => ("Преподаватель", "Расписание, дисциплины и группы, в которых вы ведёте занятия."),
            "Student" => ("Студент", "Актуальное расписание вашей группы на каждый день."),
            _ => ("Методист", "Управление группами, дисциплинами и аудиторным фондом колледжа.")
        };

        Title = "Рабочее пространство";
        Subtitle = "Ключевые разделы EduCore собраны в одном окне.";
    }
}
