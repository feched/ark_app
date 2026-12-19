namespace API_ARK.DTOs
{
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

        /// <summary>Код вида занятия (Theory/Practice); пусто для старой нагрузки.</summary>
        public string LessonType { get; set; } = string.Empty;

        /// <summary>Название вида занятия (Теория/Практика).</summary>
        public string LessonTypeName { get; set; } = string.Empty;

        /// <summary>Подгруппа для практики по подгруппам.</summary>
        public int? SubgroupId { get; set; }
        public string SubgroupNumber { get; set; } = string.Empty;

        /// <summary>Номер семестра (1–12); NULL — нагрузка на все семестры.</summary>
        public int? SemesterNumber { get; set; }

        public string SemesterLabel => SemesterNumber.HasValue
            ? $"{SemesterNumber.Value} семестр"
            : "Все семестры";

        public bool HasLessonType => !string.IsNullOrWhiteSpace(LessonType);

        public string HoursLabel => HasLessonType && TotalQuantityHours.HasValue
            ? $"{LessonTypeName} — {TotalQuantityHours.Value} ч ({ScopeLabel})"
            : TotalQuantityHours.HasValue
                ? $"{TotalQuantityHours.Value} ч." + (IsSubgrouped ? " · по подгруппам" : string.Empty)
                : string.Empty;

        public string ScopeLabel => !HasLessonType
            ? string.Empty
            : SubgroupId.HasValue
                ? $"подгруппа {SubgroupNumber}"
                : "вся группа";

        public string SubgroupMarker => IsSubgrouped ? "по подгруппам" : string.Empty;
    }

    /// <summary>Запрос на закрепление дисциплины за преподавателем.</summary>
    public class WorkloadRequest
    {
        public int TeacherId { get; set; }
        public int DisciplineId { get; set; }

        /// <summary>Учебный план, из которого выбрана дисциплина.</summary>
        public int? CurriculumId { get; set; }

        public int? GroupId { get; set; }
        public int? TotalQuantityHours { get; set; }

        /// <summary>Вид занятия: Theory/Практика/Practice. Пусто — старая нагрузка.</summary>
        public string? LessonType { get; set; }

        /// <summary>Подгруппа для практики по подгруппам.</summary>
        public int? SubgroupId { get; set; }

        /// <summary>
        /// Номер семестра (1–12). Пусто — старая нагрузка на все семестры.
        /// </summary>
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
        public string DisplayName => $"{CodeSpecialization} — {NameSpecialization}";
    }

    /// <summary>Запрос на закрепление специальности за преподавателем.</summary>
    public class TeacherSpecializationRequest
    {
        public int TeacherId { get; set; }
        public int SpecializationId { get; set; }
    }
}
