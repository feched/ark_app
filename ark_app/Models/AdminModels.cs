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
    public string? Description { get; set; }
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
    public DateTime CreatedAt { get; set; }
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
}

public class CurriculumItemRequest
{
    public int Index { get; set; }
    public int DisciplineId { get; set; }
    public List<SemesterLoadRequest> SemesterLoads { get; set; } = new();
}

public class SemesterLoadDto
{
    public int Id { get; set; }
    public int SemesterNumber { get; set; }
    public int Hours { get; set; }
}

public class CurriculumItemDto
{
    public int Id { get; set; }
    public int Index { get; set; }
    public int DisciplineId { get; set; }
    public string DisciplineName { get; set; } = string.Empty;
    public List<SemesterLoadDto> SemesterLoads { get; set; } = new();
    public int TotalHours => SemesterLoads.Sum(load => load.Hours);
    public string LoadsSummary => string.Join(", ",
        SemesterLoads.OrderBy(load => load.SemesterNumber)
                     .Select(load => $"{load.SemesterNumber} сем.: {load.Hours} ч."));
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

    public string Summary => $"{ItemCount} дисциплин · {TotalHours} ч.";
}

public class CurriculumDetailDto : CurriculumDto
{
    public List<CurriculumItemDto> Items { get; set; } = new();
}
