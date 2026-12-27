namespace API_ARK.DTOs
{
    /// <summary>Сколько связанных записей мешает удалению сущности.</summary>
    public class DependencyInfoDto
    {
        public int Count { get; set; }
        public string Details { get; set; } = string.Empty;
    }

    public class RoleDto
    {
        public int Id { get; set; }
        public string NameRole { get; set; } = string.Empty;
        /// <summary>Русский псевдоним роли из таблицы roles (столбец alias).</summary>
        public string? Alias { get; set; }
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
        /// <summary>Русский псевдоним роли для отображения в интерфейсе.</summary>
        public string RoleAlias { get; set; } = string.Empty;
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
        /// <summary>Если пусто — пароль не меняется.</summary>
        public string? Password { get; set; }
        public string LastName { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string? Patronymic { get; set; }
        public string? Email { get; set; }
        public int RoleId { get; set; }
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

    public class SubgroupRequest
    {
        public int GroupId { get; set; }
        public string NumberSubgroup { get; set; } = string.Empty;
    }

    public class LessonTimeRequest
    {
        public int CorpusId { get; set; }
        public string NumberLesson { get; set; } = string.Empty;
        /// <summary>Время в формате HH:mm.</summary>
        public string TimeStart { get; set; } = string.Empty;
        /// <summary>Время в формате HH:mm.</summary>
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
        /// <summary>Индекс из учебного плана (ОУД.01, СГ.02 и т. п.).</summary>
        public string? Code { get; set; }
        public int DisciplineId { get; set; }
        public List<SemesterLoadRequest> SemesterLoads { get; set; } = new();

        /// <summary>Дисциплина делится на подгруппы.</summary>
        public bool IsSubgrouped { get; set; }

        /// <summary>Общая нагрузка (колонка F). 0 — не передан, сохраняется текущее значение.</summary>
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
    }

    public class CurriculumItemDto
    {
        public int Id { get; set; }
        public int Index { get; set; }
        public string? Code { get; set; }
        public int DisciplineId { get; set; }
        public string DisciplineName { get; set; } = string.Empty;
        public List<SemesterLoadDto> SemesterLoads { get; set; } = new();

        /// <summary>Дисциплина делится на подгруппы.</summary>
        public bool IsSubgrouped { get; set; }

        public int TotalLoad { get; set; }
        public int IndependentWork { get; set; }
        public int TotalClasses { get; set; }
        public int Theory { get; set; }
        public int Labs { get; set; }
        public int Coursework { get; set; }
        public int Practice { get; set; }
        public int Consultations { get; set; }
        public int Attestation { get; set; }

        public int SemesterTotal => SemesterLoads.Sum(load => load.Hours);
        public int TotalHours => TotalLoad > 0 ? TotalLoad : SemesterTotal;
        public int ComputedTotal => SemesterTotal + IndependentWork + Consultations + Attestation;
        public bool HasConvergenceWarning => TotalLoad > 0 && ComputedTotal != TotalLoad;

        public string LoadsSummary => string.Join(", ",
            SemesterLoads.OrderBy(load => load.SemesterNumber)
                         .Select(load => $"{load.SemesterNumber} сем.: {load.Hours} ч."));
    }

    public class CurriculumSummaryDto
    {
        public int Id { get; set; }
        public int SpecializationId { get; set; }
        public string SpecializationName { get; set; } = string.Empty;
        public int Year { get; set; }
        public string? Name { get; set; }
        public int ItemCount { get; set; }
        public int TotalHours { get; set; }
    }

    public class CurriculumDetailDto : CurriculumSummaryDto
    {
        public List<CurriculumItemDto> Items { get; set; } = new();
    }

    /// <summary>Подтверждение импорта: распознанные строки сохраняются в выбранный план.</summary>
    public class CurriculumImportConfirmRequest
    {
        public int CurriculumId { get; set; }

        /// <summary>Удалить текущие строки плана перед импортом.</summary>
        public bool ReplaceExisting { get; set; } = true;

        /// <summary>Итоговая нагрузка из Excel (строка «Всего»), если найдена.</summary>
        public int? TotalLoad { get; set; }

        public List<CurriculumImportConfirmItem> Items { get; set; } = new();
    }

    public class CurriculumImportConfirmItem
    {
        /// <summary>Номер строки в исходном Excel — для сообщений об ошибках.</summary>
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
}
