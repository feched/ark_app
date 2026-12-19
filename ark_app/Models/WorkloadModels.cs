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

    public bool HasLessonType => !string.IsNullOrWhiteSpace(LessonType);
    public string HoursLabel => HasLessonType && TotalQuantityHours.HasValue
        ? $"{LessonTypeName} — {TotalQuantityHours.Value} ч ({ScopeLabel})"
        : TotalQuantityHours.HasValue
            ? $"{TotalQuantityHours.Value} ч." + (IsSubgrouped ? " · по подгруппам" : string.Empty)
            : "—";
    public string SubgroupMarker => IsSubgrouped ? "по подгруппам" : string.Empty;

    /// <summary>Код вида занятия (Theory/Practice); пусто для старой нагрузки.</summary>
    public string LessonType { get; set; } = string.Empty;

    /// <summary>Название вида занятия (Теория/Практика).</summary>
    public string LessonTypeName { get; set; } = string.Empty;

    public int? SubgroupId { get; set; }
    public string SubgroupNumber { get; set; } = string.Empty;

    /// <summary>Номер семестра (1–12); NULL — нагрузка на все семестры.</summary>
    public int? SemesterNumber { get; set; }

    public string SemesterLabel => SemesterNumber.HasValue
        ? $"{SemesterNumber.Value} семестр"
        : "Все семестры";

    public string ScopeLabel => !HasLessonType
        ? string.Empty
        : SubgroupId.HasValue
            ? $"подгруппа {SubgroupNumber}"
            : "вся группа";

    public string Summary => string.IsNullOrWhiteSpace(CurriculumName)
        ? DisciplineName
        : $"{DisciplineName} · {CurriculumName}";
}

public class LessonTypeOption
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

/// <summary>Семестр в селекторе нагрузки.</summary>
public class SemesterOption
{
    public int Number { get; set; }
    public string Name => $"{Number} семестр";
}

public class WorkloadRequest
{
    public int TeacherId { get; set; }
    public int DisciplineId { get; set; }
    public int? CurriculumId { get; set; }
    public int? GroupId { get; set; }
    public int? TotalQuantityHours { get; set; }
    public string? LessonType { get; set; }
    public int? SubgroupId { get; set; }
    public int? SemesterNumber { get; set; }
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
