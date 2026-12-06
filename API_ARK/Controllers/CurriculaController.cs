using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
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

    public CurriculaController(AppDbContext db)
    {
        _db = db;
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

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CurriculumRequest request)
    {
        var error = await ValidateAsync(request);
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

        var error = await ValidateAsync(request);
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
            Index = request.Index
        };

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

        _db.SemesterLoads.RemoveRange(loads);
        _db.CurriculumItems.Remove(item);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string?> ValidateAsync(CurriculumRequest request)
    {
        if (!await _db.Specializations.AnyAsync(s => s.Id == request.SpecializationId))
            return "Специальность не найдена";
        if (request.Year is < 2000 or > 2100)
            return "Год набора должен быть в диапазоне 2000–2100";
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
        foreach (var load in loads.Where(load => load.Hours > 0))
        {
            _db.SemesterLoads.Add(new SemesterLoad
            {
                CurriculumItemId = itemId,
                SemesterNumber = load.SemesterNumber,
                Hours = load.Hours
            });
        }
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
        TotalHours = curriculum.Items.SelectMany(i => i.SemesterLoads).Sum(load => load.Hours)
    };

    private static CurriculumDetailDto MapDetail(Curriculum curriculum) => new()
    {
        Id = curriculum.Id,
        SpecializationId = curriculum.SpecializationId,
        SpecializationName = curriculum.Specialization?.NameSpecialization ?? string.Empty,
        Year = curriculum.Year,
        Name = curriculum.Name,
        ItemCount = curriculum.Items.Count,
        TotalHours = curriculum.Items.SelectMany(i => i.SemesterLoads).Sum(load => load.Hours),
        Items = curriculum.Items
            .OrderBy(i => i.Index)
            .Select(MapItem)
            .ToList()
    };

    private static CurriculumItemDto MapItem(CurriculumItem item) => new()
    {
        Id = item.Id,
        Index = item.Index,
        DisciplineId = item.DisciplineId,
        DisciplineName = item.Discipline?.NameDiscipline ?? string.Empty,
        SemesterLoads = item.SemesterLoads
            .OrderBy(load => load.SemesterNumber)
            .Select(load => new SemesterLoadDto
            {
                Id = load.Id,
                SemesterNumber = load.SemesterNumber,
                Hours = load.Hours
            })
            .ToList()
    };
}
