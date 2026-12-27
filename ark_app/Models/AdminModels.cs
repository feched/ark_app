namespace ark_app.Models;

/// <summary>Информация о связанных записях, мешающих удалению.</summary>
public class DependencyInfo
{
    public int Count { get; set; }
    public string Details { get; set; } = string.Empty;
}

/// <summary>Результат изменяющей операции API.</summary>
public sealed class ApiResult
{
    public bool Success { get; init; }
    public string? Error { get; init; }

    public static ApiResult Ok() => new() { Success = true };
    public static ApiResult Fail(string? error) => new() { Success = false, Error = error };
}

public class RoleDto
{
    public int Id { get; set; }
    public string NameRole { get; set; } = string.Empty;
    /// <summary>Русский псевдоним роли из БД (roles.alias).</summary>
    public string? Alias { get; set; }
    public string? Description { get; set; }

    /// <summary>Что показывать пользователю: псевдоним, а при его отсутствии — системное имя.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Alias) ? NameRole : Alias!;
}

public class UserDto
{
    public int Id { get; set; }
    public string Login { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string? Patronymic { get; set; }
    public string? Email { get; set; }
    public int RoleId { get; set; }
    public string Role { get; set; } = string.Empty;
    /// <summary>Русский псевдоним роли из БД для отображения в списке.</summary>
    public string RoleAlias { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string RoleDisplay => string.IsNullOrWhiteSpace(RoleAlias) ? Role : RoleAlias;
    public string FullName => string.Join(" ",
        new[] { LastName, FirstName, Patronymic }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
}

public class CreateUserRequest
{
    public string Login { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string? Patronymic { get; set; }
    public string? Email { get; set; }
    public int RoleId { get; set; }
}

public class UpdateUserRequest
{
    public string Login { get; set; } = string.Empty;
    public string? Password { get; set; }
    public string LastName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string? Patronymic { get; set; }
    public string? Email { get; set; }
    public int RoleId { get; set; }
}

public class BuildingDto
{
    public int Id { get; set; }
    public string NameCorpus { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int GroupCount { get; set; }
    public int CabinetCount { get; set; }
    public int LessonCount { get; set; }
}

public class CorpusRequest
{
    public string NameCorpus { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class CabinetRequest
{
    public string NumCab { get; set; } = string.Empty;
    public int? CorpusId { get; set; }
    public int? TypeCabinetId { get; set; }
}

public class DisciplineRequest
{
    public string NameDiscipline { get; set; } = string.Empty;
}

public class SpecializationRequest
{
    public string CodeSpecialization { get; set; } = string.Empty;
    public string NameSpecialization { get; set; } = string.Empty;
}

public class SubgroupDto
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public string GroupNumber { get; set; } = string.Empty;
    public string NumberSubgroup { get; set; } = string.Empty;
    public string DisplayName => $"{GroupNumber} · подгруппа {NumberSubgroup}";
}

public class SubgroupRequest
{
    public int GroupId { get; set; }
    public string NumberSubgroup { get; set; } = string.Empty;
}

public class CabinetTypeDto
{
    public int Id { get; set; }
    public string NameTypeCabinet { get; set; } = string.Empty;
}

public class LessonTimeDto
{
    public int Id { get; set; }
    public int CorpusId { get; set; }
    public string CorpusName { get; set; } = string.Empty;
    public string NumberLesson { get; set; } = string.Empty;
    public string TimeStart { get; set; } = string.Empty;
    public string TimeEnd { get; set; } = string.Empty;
}

public class LessonTimeRequest
{
    public int CorpusId { get; set; }
    public string NumberLesson { get; set; } = string.Empty;
    public string TimeStart { get; set; } = string.Empty;
    public string TimeEnd { get; set; } = string.Empty;
}

public class CurriculumRequest
{
    public int SpecializationId { get; set; }
    public int Year { get; set; }
    public string? Name { get; set; }
}

public class SemesterLoadRequest
{
    public int SemesterNumber { get; set; }
    public int Hours { get; set; }
    public bool IsExam { get; set; }
    public bool IsTest { get; set; }
    public bool IsDiffTest { get; set; }
}

public class CurriculumItemRequest
{
    public int Index { get; set; }
    public string? Code { get; set; }
    public int DisciplineId { get; set; }
    public bool IsSubgrouped { get; set; }
    public List<SemesterLoadRequest> SemesterLoads { get; set; } = new();
    public int TotalLoad { get; set; }
    public int IndependentWork { get; set; }
    public int TotalClasses { get; set; }
    public int Theory { get; set; }
    public int Labs { get; set; }
    public int Coursework { get; set; }
    public int Practice { get; set; }
    public int Consultations { get; set; }
    public int Attestation { get; set; }
}

public class SemesterLoadDto
{
    public int Id { get; set; }
    public int SemesterNumber { get; set; }
    public int Hours { get; set; }
    public bool IsExam { get; set; }
    public bool IsTest { get; set; }
    public bool IsDiffTest { get; set; }

    public string Header => $"{SemesterNumber} сем.";
    public string HoursText => $"{Hours} ч.";
    public bool HasAttestation => IsExam || IsTest || IsDiffTest;
    public string AttestationLabel =>
        IsExam ? "Экзамен" :
        IsDiffTest ? "Диф. зачёт" :
        IsTest ? "Зачёт" :
        string.Empty;
}

public class CurriculumItemDto
{
    public int Id { get; set; }
    public int Index { get; set; }
    public string? Code { get; set; }
    public int DisciplineId { get; set; }
    public string DisciplineName { get; set; } = string.Empty;
    public bool IsSubgrouped { get; set; }
    public List<SemesterLoadDto> SemesterLoads { get; set; } = new();
    public int TotalLoad { get; set; }
    public int IndependentWork { get; set; }
    public int TotalClasses { get; set; }
    public int Theory { get; set; }
    public int Labs { get; set; }
    public int Coursework { get; set; }
    public int Practice { get; set; }
    public int Consultations { get; set; }
    public int Attestation { get; set; }

    public string DisplayIndex => string.IsNullOrWhiteSpace(Code) ? Index.ToString() : Code;
    public bool HasSplit => IsSubgrouped;
    public string SplitLabel => IsSubgrouped ? "Делится на подгруппы" : string.Empty;
    public string SearchLabel => string.IsNullOrWhiteSpace(Code)
        ? DisciplineName
        : $"{Code} — {DisciplineName}";
    public int SemesterTotal => SemesterLoads.Sum(load => load.Hours);
    public int TotalHours => TotalLoad > 0 ? TotalLoad : SemesterTotal;
    public int ComputedTotal => SemesterTotal + IndependentWork + Consultations + Attestation;
    public bool HasConvergenceWarning => TotalLoad > 0 && ComputedTotal != TotalLoad;

    public string LoadsSummary => string.Join(", ",
        SemesterLoads.OrderBy(load => load.SemesterNumber)
                     .Select(load => $"{load.SemesterNumber} сем.: {load.Hours} ч."));

    public string TotalSummary => $"{TotalHours} ч.";
    public string LabsSummary => $"Лабораторные/практические: {Labs} ч.";
    public int BaseWorkloadHours => TotalLoad > 0
        ? TotalLoad
        : SemesterTotal > 0
            ? SemesterTotal
            : Theory + Labs + Practice + Coursework + Consultations + Attestation;
    public int WorkloadHours => BaseWorkloadHours + (IsSubgrouped ? Labs : 0);
    public string WorkloadHoursLabel => $"{WorkloadHours} ч." +
        (IsSubgrouped ? " · по подгруппам" : string.Empty);
    public string LoadBreakdown =>
        $"Самостоятельная работа: {IndependentWork} ч. · " +
        $"Лабораторные/практические: {Labs} ч. · " +
        $"Консультации: {Consultations} ч. · " +
        $"Аттестация: {Attestation} ч. · " +
        $"Всего занятий: {TotalClasses} ч.";

    public string AttestationSummary
    {
        get
        {
            var parts = new List<string>();
            var exams = SemesterLoads.Where(load => load.IsExam)
                .Select(load => load.SemesterNumber).ToList();
            var tests = SemesterLoads.Where(load => load.IsTest)
                .Select(load => load.SemesterNumber).ToList();
            var diffTests = SemesterLoads.Where(load => load.IsDiffTest)
                .Select(load => load.SemesterNumber).ToList();

            if (exams.Count > 0)
                parts.Add($"Экзамен: {string.Join(", ", exams)}");
            if (tests.Count > 0)
                parts.Add($"Зачёт: {string.Join(", ", tests)}");
            if (diffTests.Count > 0)
                parts.Add($"Диф. зачёт: {string.Join(", ", diffTests)}");

            return parts.Count == 0 ? string.Empty : string.Join(" · ", parts);
        }
    }

    public string ConvergenceMessage =>
        $"Сумма по семестрам и видам нагрузки: {ComputedTotal} ч., " +
        $"итог по плану: {TotalLoad} ч. Расхождение {Math.Abs(ComputedTotal - TotalLoad)} ч.";
}

public class CurriculumDto
{
    public int Id { get; set; }
    public int SpecializationId { get; set; }
    public string SpecializationName { get; set; } = string.Empty;
    public int Year { get; set; }
    public string? Name { get; set; }
    public int ItemCount { get; set; }
    public int TotalHours { get; set; }
    public string DisplayName => string.IsNullOrWhiteSpace(Name)
        ? $"{SpecializationName} · {Year}"
        : $"{Name} · {SpecializationName} · {Year}";

    public string Summary => $"{Year} год · {ItemCount} дисциплин · {TotalHours} ч.";
}

public class CurriculumDetailDto : CurriculumDto
{
    public List<CurriculumItemDto> Items { get; set; } = new();
}

// --- Импорт учебного плана из Excel (M9) ---

public sealed class CurriculumImportPreviewResult
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public CurriculumImportPreviewDto? Preview { get; init; }

    public static CurriculumImportPreviewResult Ok(CurriculumImportPreviewDto preview) =>
        new() { Success = true, Preview = preview };

    public static CurriculumImportPreviewResult Fail(string? error) =>
        new() { Success = false, Error = error };
}

public class CurriculumImportPreviewDto
{
    public string FileName { get; set; } = string.Empty;
    public string SheetName { get; set; } = string.Empty;
    public int? CurriculumId { get; set; }
    public List<CurriculumImportRowDto> Rows { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public int RecognizedCount { get; set; }
    public int SkippedCount { get; set; }
    public int IgnoredCount { get; set; }
    public int TotalHours { get; set; }
    public int SemesterTotal { get; set; }
    public int RowTotalLoad { get; set; }
}

public class CurriculumImportRowDto
{
    public int RowNumber { get; set; }
    public string Index { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<SemesterLoadDto> SemesterHours { get; set; } = new();
    public bool IsRecognized { get; set; }
    public string? Message { get; set; }

    public int TotalLoad { get; set; }
    public int IndependentWork { get; set; }
    public int TotalClasses { get; set; }
    public int Theory { get; set; }
    public int Labs { get; set; }
    public int Coursework { get; set; }
    public int Practice { get; set; }
    public int Consultations { get; set; }
    public int Attestation { get; set; }

    public int SemesterTotal => SemesterHours.Sum(load => load.Hours);
    public int TotalHours => TotalLoad > 0 ? TotalLoad : SemesterTotal;
    public string LoadsSummary => string.Join(", ",
        SemesterHours.OrderBy(load => load.SemesterNumber)
                     .Select(load => $"{load.SemesterNumber} сем.: {load.Hours} ч."));

    public int Semester1 => HoursFor(1);
    public int Semester2 => HoursFor(2);
    public int Semester3 => HoursFor(3);
    public int Semester4 => HoursFor(4);
    public int Semester5 => HoursFor(5);
    public int Semester6 => HoursFor(6);
    public int Semester7 => HoursFor(7);
    public int Semester8 => HoursFor(8);
    public string Status => IsRecognized ? "Готово" : "Не распознано";
    public string Detail => IsRecognized ? LoadsSummary : Message ?? "Не распознано";

    private int HoursFor(int semester) =>
        SemesterHours.FirstOrDefault(load => load.SemesterNumber == semester)?.Hours ?? 0;
}

public class CurriculumImportConfirmRequest
{
    public int CurriculumId { get; set; }
    public bool ReplaceExisting { get; set; } = true;
    public int? TotalLoad { get; set; }
    public List<CurriculumImportConfirmItem> Items { get; set; } = new();
}

public class CurriculumImportConfirmItem
{
    public int RowNumber { get; set; }
    public string? Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<SemesterLoadRequest> SemesterLoads { get; set; } = new();
    public int TotalLoad { get; set; }
    public int IndependentWork { get; set; }
    public int TotalClasses { get; set; }
    public int Theory { get; set; }
    public int Labs { get; set; }
    public int Coursework { get; set; }
    public int Practice { get; set; }
    public int Consultations { get; set; }
    public int Attestation { get; set; }
}

public class CurriculumImportConfirmResultDto
{
    public int CurriculumId { get; set; }
    public int ItemCount { get; set; }
    public int CreatedDisciplines { get; set; }
    public int TotalHours { get; set; }
}
