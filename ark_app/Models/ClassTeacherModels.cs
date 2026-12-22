namespace ark_app.Models;

/// <summary>Группа с закреплённым классным руководителем (M17).</summary>
public class ClassTeacherDto
{
    public int GroupId { get; set; }
    public string NumberGroup { get; set; } = string.Empty;
    public string CourseName { get; set; } = string.Empty;
    public string SpecializationName { get; set; } = string.Empty;
    public int? TeacherId { get; set; }
    public string? TeacherName { get; set; }

    public bool HasTeacher => TeacherId.HasValue;

    public string TeacherLabel => HasTeacher ? TeacherName ?? "—" : "Не назначен";
}
