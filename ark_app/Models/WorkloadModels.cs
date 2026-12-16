namespace ark_app.Models;

/// <summary>Закрепление дисциплины за преподавателем (нагрузка).</summary>
public class WorkloadDto
{
    public int Id { get; set; }
    public int? TeacherId { get; set; }
    public string TeacherName { get; set; } = string.Empty;
    public int? DisciplineId { get; set; }
    public string DisciplineName { get; set; } = string.Empty;
    public int? CurriculumId { get; set; }
    public string CurriculumName { get; set; } = string.Empty;
    public int? GroupId { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public int? TotalQuantityHours { get; set; }

    /// <summary>Дисциплина в плане делится на подгруппы.</summary>
    public bool IsSubgrouped { get; set; }

    /// <summary>Лабораторные/практические часы строки плана.</summary>
    public int PracticalHours { get; set; }

    /// <summary>Базовая нагрузка строки плана до удвоения подгрупп.</summary>
    public int BaseHours { get; set; }

    public bool HasHours => TotalQuantityHours.HasValue;
    public string HoursLabel => TotalQuantityHours.HasValue
        ? $"{TotalQuantityHours.Value} ч." + (IsSubgrouped ? " · по подгруппам" : string.Empty)
        : "—";
    public string SubgroupMarker => IsSubgrouped ? "по подгруппам" : string.Empty;

    public string Summary => string.IsNullOrWhiteSpace(CurriculumName)
        ? DisciplineName
        : $"{DisciplineName} · {CurriculumName}";
}

public class WorkloadRequest
{
    public int TeacherId { get; set; }
    public int DisciplineId { get; set; }
    public int? CurriculumId { get; set; }
    public int? GroupId { get; set; }
    public int? TotalQuantityHours { get; set; }
}

/// <summary>Закрепление специальности за преподавателем.</summary>
public class TeacherSpecializationDto
{
    public int Id { get; set; }
    public int TeacherId { get; set; }
    public string TeacherName { get; set; } = string.Empty;
    public int SpecializationId { get; set; }
    public string CodeSpecialization { get; set; } = string.Empty;
    public string NameSpecialization { get; set; } = string.Empty;

    public string DisplayName => string.IsNullOrWhiteSpace(NameSpecialization)
        ? CodeSpecialization
        : $"{CodeSpecialization} — {NameSpecialization}";
}

public class TeacherSpecializationRequest
{
    public int TeacherId { get; set; }
    public int SpecializationId { get; set; }
}
