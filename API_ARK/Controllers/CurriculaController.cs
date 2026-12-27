using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using ARK_Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Учебные планы: заголовок плана, строки-дисциплины и часы по семестрам.
/// Полностью административный раздел.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class CurriculaController : ControllerBase
{
    private const int MinSemester = 1;
    private const int MaxSemester = 12;

    private readonly AppDbContext _db;
    private readonly CurriculumExcelParser _excelParser;

    public CurriculaController(AppDbContext db, CurriculumExcelParser excelParser)
    {
        _db = db;
        _excelParser = excelParser;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var curricula = await _db.Curricula
            .AsNoTracking()
            .Include(c => c.Specialization)
            .Include(c => c.Items)
            .ThenInclude(i => i.SemesterLoads)
            .OrderBy(c => c.Specialization!.NameSpecialization)
            .ThenBy(c => c.Year)
            .ToListAsync();

        return Ok(curricula.Select(MapSummary));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var curriculum = await LoadCurriculumAsync(id);
        return curriculum is null
            ? NotFound(new { message = "Учебный план не найден" })
            : Ok(MapDetail(curriculum));
    }

    [HttpGet("{id:int}/dependencies")]
    public async Task<IActionResult> GetDependencies(int id)
    {
        var curriculum = await _db.Curricula.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (curriculum is null)
            return NotFound(new { message = "Учебный план не найден" });

        return Ok(await CountDependenciesAsync(id));
    }

    [HttpPost("import")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> Import([FromForm] IFormFile? file, [FromQuery] int? curriculumId)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Выберите файл Excel (.xlsx)" });

        if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Поддерживаются только файлы .xlsx" });

        if (curriculumId.HasValue &&
            !await _db.Curricula.AnyAsync(c => c.Id == curriculumId.Value))
        {
            return NotFound(new { message = "Учебный план не найден" });
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var preview = _excelParser.Parse(stream, file.FileName, curriculumId);
            return Ok(preview);
        }
        catch (CurriculumExcelParseException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return BadRequest(new { message = "Не удалось разобрать файл Excel." });
        }
    }

    [HttpPost("import/confirm")]
    public async Task<IActionResult> ConfirmImport([FromBody] CurriculumImportConfirmRequest request)
    {
        if (request.CurriculumId <= 0)
            return BadRequest(new { message = "Выберите учебный план для импорта" });

        var curriculum = await _db.Curricula
            .FirstOrDefaultAsync(c => c.Id == request.CurriculumId);
        if (curriculum is null)
            return NotFound(new { message = "Учебный план не найден" });

        if (request.Items.Count == 0)
            return BadRequest(new { message = "Нет распознанных строк для сохранения" });

        var existingItems = await _db.CurriculumItems
            .Where(item => item.CurriculumId == request.CurriculumId)
            .ToListAsync();

        if (!request.ReplaceExisting && existingItems.Count > 0)
        {
            return BadRequest(new
            {
                message = "В плане уже есть строки. Включите замену существующих строк или выберите другой план."
            });
        }

        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in request.Items)
        {
            var name = Normalize(item.Name);
            if (string.IsNullOrWhiteSpace(name))
            {
                return BadRequest(new
                {
                    message = $"Строка {item.RowNumber}: не указано наименование дисциплины"
                });
            }

            var code = Normalize(item.Code);
            if (code is not null && !codes.Add(code))
            {
                return BadRequest(new
                {
                    message = $"Строка {item.RowNumber}: индекс «{code}» встречается в импорте дважды"
                });
            }

            var semesters = new HashSet<int>();
            var hasHours = false;
            foreach (var load in item.SemesterLoads)
            {
                if (load.SemesterNumber is < MinSemester or > MaxSemester)
                {
                    return BadRequest(new
                    {
                        message = $"Строка {item.RowNumber}: номер семестра должен быть от {MinSemester} до {MaxSemester}"
                    });
                }

                if (load.Hours < 0)
                {
                    return BadRequest(new
                    {
                        message = $"Строка {item.RowNumber}: количество часов не может быть отрицательным"
                    });
                }

                if (!semesters.Add(load.SemesterNumber))
                {
                    return BadRequest(new
                    {
                        message = $"Строка {item.RowNumber}: часы за один семестр указаны дважды"
                    });
                }

                hasHours |= load.Hours > 0;
            }

            if (!hasHours)
            {
                return BadRequest(new
                {
                    message = $"Строка {item.RowNumber}: не указаны часы по семестрам"
                });
            }

            if (item.TotalLoad < 0 ||
                item.IndependentWork < 0 ||
                item.TotalClasses < 0 ||
                item.Theory < 0 ||
                item.Labs < 0 ||
                item.Coursework < 0 ||
                item.Practice < 0 ||
                item.Consultations < 0 ||
                item.Attestation < 0)
            {
                return BadRequest(new
                {
                    message = $"Строка {item.RowNumber}: часы нагрузки не могут быть отрицательными"
                });
            }
        }

        var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync()
            : null;

        try
        {
            if (existingItems.Count > 0)
            {
                var itemIds = existingItems.Select(item => item.Id).ToList();
                var existingLoads = await _db.SemesterLoads
                    .Where(load => itemIds.Contains(load.CurriculumItemId))
                    .ToListAsync();

                _db.SemesterLoads.RemoveRange(existingLoads);
                _db.CurriculumItems.RemoveRange(existingItems);
                await _db.SaveChangesAsync();
            }

            var disciplines = await _db.Disciplines.ToListAsync();
            var disciplinesByName = disciplines
                .GroupBy(discipline =>
                    (Normalize(discipline.NameDiscipline) ?? string.Empty).ToLowerInvariant())
                .ToDictionary(group => group.Key, group => group.First());

            var createdDisciplines = 0;
            var semesterHours = 0;
            var itemTotalLoad = 0;
            var index = 0;

            foreach (var item in request.Items)
            {
                var name = Normalize(item.Name)!;
                var normalizedName = name.ToLowerInvariant();
                if (!disciplinesByName.TryGetValue(normalizedName, out var discipline))
                {
                    discipline = new Discipline { NameDiscipline = name };
                    _db.Disciplines.Add(discipline);
                    disciplinesByName[normalizedName] = discipline;
                    createdDisciplines++;
                }

                var curriculumItem = new CurriculumItem
                {
                    CurriculumId = request.CurriculumId,
                    Discipline = discipline,
                    Index = ++index,
                    Code = Normalize(item.Code),
                    TotalLoad = item.TotalLoad,
                    IndependentWork = item.IndependentWork,
                    TotalClasses = item.TotalClasses,
                    Theory = item.Theory,
                    Labs = item.Labs,
                    Coursework = item.Coursework,
                    Practice = item.Practice,
                    Consultations = item.Consultations,
                    Attestation = item.Attestation
                };

                foreach (var load in item.SemesterLoads)
                {
                    curriculumItem.SemesterLoads.Add(new SemesterLoad
                    {
                        SemesterNumber = load.SemesterNumber,
                        Hours = load.Hours,
                        IsExam = load.IsExam,
                        IsTest = load.IsTest,
                        IsDiffTest = load.IsDiffTest
                    });
                    semesterHours += load.Hours;
                }

                itemTotalLoad += item.TotalLoad > 0 ? item.TotalLoad : item.SemesterLoads.Sum(load => load.Hours);
                _db.CurriculumItems.Add(curriculumItem);
            }

            curriculum.TotalLoad = request.TotalLoad is > 0 ? request.TotalLoad : null;

            await _db.SaveChangesAsync();

            if (transaction is not null)
                await transaction.CommitAsync();

            return Ok(new CurriculumImportConfirmResultDto
            {
                CurriculumId = request.CurriculumId,
                ItemCount = request.Items.Count,
                CreatedDisciplines = createdDisciplines,
                TotalHours = request.TotalLoad is > 0
                    ? request.TotalLoad.Value
                    : (itemTotalLoad > 0 ? itemTotalLoad : semesterHours)
            });
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync();
            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CurriculumRequest request)
    {
        var error = await ValidateAsync(request, excludedId: null);
        if (error is not null)
            return BadRequest(new { message = error });

        var curriculum = new Curriculum
        {
            SpecializationId = request.SpecializationId,
            Year = request.Year,
            Name = Normalize(request.Name),
            CreatedAt = DateTime.UtcNow
        };

        _db.Curricula.Add(curriculum);
        await _db.SaveChangesAsync();

        var created = await LoadCurriculumAsync(curriculum.Id);
        return StatusCode(StatusCodes.Status201Created, MapDetail(created!));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] CurriculumRequest request)
    {
        var curriculum = await _db.Curricula.FirstOrDefaultAsync(c => c.Id == id);
        if (curriculum is null)
            return NotFound(new { message = "Учебный план не найден" });

        var error = await ValidateAsync(request, excludedId: id);
        if (error is not null)
            return BadRequest(new { message = error });

        curriculum.SpecializationId = request.SpecializationId;
        curriculum.Year = request.Year;
        curriculum.Name = Normalize(request.Name);
        await _db.SaveChangesAsync();

        var updated = await LoadCurriculumAsync(id);
        return Ok(MapDetail(updated!));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] bool cascade = false)
    {
        var curriculum = await _db.Curricula.FirstOrDefaultAsync(c => c.Id == id);
        if (curriculum is null)
            return NotFound(new { message = "Учебный план не найден" });

        var dependencies = await CountDependenciesAsync(id);
        if (dependencies.Count > 0 && !cascade)
            return Conflict(dependencies);

        var items = await _db.CurriculumItems.Where(i => i.CurriculumId == id).ToListAsync();
        if (items.Count > 0)
        {
            var itemIds = items.Select(i => i.Id).ToList();
            var loads = await _db.SemesterLoads
                .Where(load => itemIds.Contains(load.CurriculumItemId))
                .ToListAsync();
            _db.SemesterLoads.RemoveRange(loads);
            _db.CurriculumItems.RemoveRange(items);
        }

        _db.Curricula.Remove(curriculum);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:int}/items")]
    public async Task<IActionResult> AddItem(int id, [FromBody] CurriculumItemRequest request)
    {
        if (!await _db.Curricula.AnyAsync(c => c.Id == id))
            return NotFound(new { message = "Учебный план не найден" });

        var error = await ValidateItemAsync(id, request, null);
        if (error is not null)
            return BadRequest(new { message = error });

        var item = new CurriculumItem
        {
            CurriculumId = id,
            DisciplineId = request.DisciplineId,
            Index = request.Index,
            Code = Normalize(request.Code),
            IsSubgrouped = request.IsSubgrouped
        };

        ApplyLoadDetails(item, request);
        await ClearCurriculumTotalAsync(id);

        _db.CurriculumItems.Add(item);
        await _db.SaveChangesAsync();

        AddLoads(item.Id, request.SemesterLoads);
        await _db.SaveChangesAsync();

        var created = await LoadItemAsync(item.Id);
        return StatusCode(StatusCodes.Status201Created, MapItem(created!));
    }

    [HttpPut("items/{itemId:int}")]
    public async Task<IActionResult> UpdateItem(int itemId, [FromBody] CurriculumItemRequest request)
    {
        var item = await _db.CurriculumItems.FirstOrDefaultAsync(i => i.Id == itemId);
        if (item is null)
            return NotFound(new { message = "Строка учебного плана не найдена" });

        var error = await ValidateItemAsync(item.CurriculumId, request, itemId);
        if (error is not null)
            return BadRequest(new { message = error });

        item.DisciplineId = request.DisciplineId;
        item.Index = request.Index;
        item.Code = Normalize(request.Code);
        item.IsSubgrouped = request.IsSubgrouped;
        ApplyLoadDetails(item, request);
        await ClearCurriculumTotalAsync(item.CurriculumId);

        var existingLoads = await _db.SemesterLoads
            .Where(load => load.CurriculumItemId == itemId)
            .ToListAsync();
        _db.SemesterLoads.RemoveRange(existingLoads);

        // Сначала фиксируем удаление старых часов, чтобы уникальный индекс
        // (curriculum_item, semester_number) не конфликтовал с новыми строками.
        await _db.SaveChangesAsync();

        AddLoads(itemId, request.SemesterLoads);
        await _db.SaveChangesAsync();

        var updated = await LoadItemAsync(itemId);
        return Ok(MapItem(updated!));
    }

    [HttpDelete("items/{itemId:int}")]
    public async Task<IActionResult> DeleteItem(int itemId)
    {
        var item = await _db.CurriculumItems.FirstOrDefaultAsync(i => i.Id == itemId);
        if (item is null)
            return NotFound(new { message = "Строка учебного плана не найдена" });

        var loads = await _db.SemesterLoads
            .Where(load => load.CurriculumItemId == itemId)
            .ToListAsync();

        await ClearCurriculumTotalAsync(item.CurriculumId);

        _db.SemesterLoads.RemoveRange(loads);
        _db.CurriculumItems.Remove(item);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string?> ValidateAsync(CurriculumRequest request, int? excludedId)
    {
        if (!await _db.Specializations.AnyAsync(s => s.Id == request.SpecializationId))
            return "Специальность не найдена";
        if (request.Year is < 2000 or > 2100)
            return "Год набора должен быть в диапазоне 2000–2100";

        // Один учебный план на специальность и год набора: не даём двойному
        // сохранению формы создать два одинаковых плана.
        var duplicate = await _db.Curricula.AnyAsync(c =>
            c.SpecializationId == request.SpecializationId &&
            c.Year == request.Year &&
            (!excludedId.HasValue || c.Id != excludedId.Value));
        if (duplicate)
            return "Учебный план для этой специальности и года набора уже существует";

        return null;
    }

    private async Task<string?> ValidateItemAsync(int curriculumId, CurriculumItemRequest request, int? excludedItemId)
    {
        if (request.Index <= 0)
            return "Порядковый номер строки должен быть положительным";
        if (!await _db.Disciplines.AnyAsync(d => d.Id == request.DisciplineId))
            return "Дисциплина не найдена";

        var duplicateIndex = await _db.CurriculumItems.AnyAsync(i =>
            i.CurriculumId == curriculumId &&
            i.Index == request.Index &&
            (!excludedItemId.HasValue || i.Id != excludedItemId.Value));
        if (duplicateIndex)
            return "Строка с таким порядковым номером уже есть в плане";

        var duplicateDiscipline = await _db.CurriculumItems.AnyAsync(i =>
            i.CurriculumId == curriculumId &&
            i.DisciplineId == request.DisciplineId &&
            (!excludedItemId.HasValue || i.Id != excludedItemId.Value));
        if (duplicateDiscipline)
            return "Эта дисциплина уже добавлена в план";

        foreach (var load in request.SemesterLoads)
        {
            if (load.SemesterNumber is < MinSemester or > MaxSemester)
                return $"Номер семестра должен быть от {MinSemester} до {MaxSemester}";
            if (load.Hours < 0)
                return "Количество часов не может быть отрицательным";
        }

        var duplicateSemester = request.SemesterLoads
            .GroupBy(load => load.SemesterNumber)
            .Any(group => group.Count() > 1);
        if (duplicateSemester)
            return "Часы за один семестр указаны дважды";

        return null;
    }

    private void AddLoads(int itemId, IEnumerable<SemesterLoadRequest> loads)
    {
        foreach (var load in loads)
        {
            _db.SemesterLoads.Add(new SemesterLoad
            {
                CurriculumItemId = itemId,
                SemesterNumber = load.SemesterNumber,
                Hours = load.Hours,
                IsExam = load.IsExam,
                IsTest = load.IsTest,
                IsDiffTest = load.IsDiffTest
            });
        }
    }

    /// <summary>
    /// Итоговые часы строки задаются импортом. При ручном редактировании
    /// нулевые значения не затирают уже сохранённую раскладку.
    /// </summary>
    private static void ApplyLoadDetails(CurriculumItem item, CurriculumItemRequest request)
    {
        if (request.TotalLoad > 0)
            item.TotalLoad = request.TotalLoad;
        if (request.IndependentWork > 0 || request.TotalLoad > 0)
            item.IndependentWork = request.IndependentWork;
        if (request.TotalClasses > 0 || request.TotalLoad > 0)
            item.TotalClasses = request.TotalClasses;
        if (request.Theory > 0 || request.TotalLoad > 0)
            item.Theory = request.Theory;
        if (request.Labs > 0 || request.TotalLoad > 0)
            item.Labs = request.Labs;
        if (request.Coursework > 0 || request.TotalLoad > 0)
            item.Coursework = request.Coursework;
        if (request.Practice > 0 || request.TotalLoad > 0)
            item.Practice = request.Practice;
        if (request.Consultations > 0 || request.TotalLoad > 0)
            item.Consultations = request.Consultations;
        if (request.Attestation > 0 || request.TotalLoad > 0)
            item.Attestation = request.Attestation;
    }

    private async Task ClearCurriculumTotalAsync(int curriculumId)
    {
        var curriculum = await _db.Curricula.FirstOrDefaultAsync(c => c.Id == curriculumId);
        if (curriculum is not null)
            curriculum.TotalLoad = null;
    }

    private async Task<DependencyInfoDto> CountDependenciesAsync(int curriculumId)
    {
        var items = await _db.CurriculumItems.CountAsync(i => i.CurriculumId == curriculumId);
        var loads = await _db.SemesterLoads
            .CountAsync(load => load.CurriculumItem != null &&
                                load.CurriculumItem.CurriculumId == curriculumId);

        return DependencyHelper.Build(
            ("строк плана", items),
            ("семестровых нагрузок", loads));
    }

    private async Task<Curriculum?> LoadCurriculumAsync(int id) =>
        await _db.Curricula
            .AsNoTracking()
            .Include(c => c.Specialization)
            .Include(c => c.Items)
            .ThenInclude(i => i.Discipline)
            .Include(c => c.Items)
            .ThenInclude(i => i.SemesterLoads)
            .FirstOrDefaultAsync(c => c.Id == id);

    private async Task<CurriculumItem?> LoadItemAsync(int id) =>
        await _db.CurriculumItems
            .AsNoTracking()
            .Include(i => i.Discipline)
            .Include(i => i.SemesterLoads)
            .FirstOrDefaultAsync(i => i.Id == id);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static CurriculumSummaryDto MapSummary(Curriculum curriculum) => new()
    {
        Id = curriculum.Id,
        SpecializationId = curriculum.SpecializationId,
        SpecializationName = curriculum.Specialization?.NameSpecialization ?? string.Empty,
        Year = curriculum.Year,
        Name = curriculum.Name,
        ItemCount = curriculum.Items.Count,
        TotalHours = CalculateTotalHours(curriculum)
    };

    private static CurriculumDetailDto MapDetail(Curriculum curriculum) => new()
    {
        Id = curriculum.Id,
        SpecializationId = curriculum.SpecializationId,
        SpecializationName = curriculum.Specialization?.NameSpecialization ?? string.Empty,
        Year = curriculum.Year,
        Name = curriculum.Name,
        ItemCount = curriculum.Items.Count,
        TotalHours = CalculateTotalHours(curriculum),
        Items = curriculum.Items
            .OrderBy(i => i.Index)
            .Select(MapItem)
            .ToList()
    };

    private static int CalculateTotalHours(Curriculum curriculum)
    {
        if (curriculum.TotalLoad is > 0)
            return curriculum.TotalLoad.Value;

        return curriculum.Items.Sum(item =>
            item.TotalLoad > 0
                ? item.TotalLoad
                : item.SemesterLoads.Sum(load => load.Hours));
    }

    private static CurriculumItemDto MapItem(CurriculumItem item) => new()
    {
        Id = item.Id,
        Index = item.Index,
        Code = item.Code,
        DisciplineId = item.DisciplineId,
        DisciplineName = item.Discipline?.NameDiscipline ?? string.Empty,
        IsSubgrouped = item.IsSubgrouped,
        TotalLoad = item.TotalLoad,
        IndependentWork = item.IndependentWork,
        TotalClasses = item.TotalClasses,
        Theory = item.Theory,
        Labs = item.Labs,
        Coursework = item.Coursework,
        Practice = item.Practice,
        Consultations = item.Consultations,
        Attestation = item.Attestation,
        SemesterLoads = item.SemesterLoads
            .OrderBy(load => load.SemesterNumber)
            .Select(load => new SemesterLoadDto
            {
                Id = load.Id,
                SemesterNumber = load.SemesterNumber,
                Hours = load.Hours,
                IsExam = load.IsExam,
                IsTest = load.IsTest,
                IsDiffTest = load.IsDiffTest
            })
            .ToList()
    };
}
