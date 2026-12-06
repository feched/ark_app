using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Корпуса. Чтение доступно всем (нужно публичному расписанию),
/// изменение и удаление — только администратору.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Methodologist,Admin")]
public class BuildingsController : ControllerBase
{
    private readonly AppDbContext _db;

    public BuildingsController(AppDbContext db)
    {
        _db = db;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var buildings = await _db.Corpus
            .AsNoTracking()
            .OrderBy(c => c.NameCorpus)
            .Select(c => new
            {
                Id = c.Id,
                NameCorpus = c.NameCorpus,
                Description = c.Description,
                GroupCount = _db.Groups.Count(g => g.CorpusId == c.Id),
                CabinetCount = _db.Cabinets.Count(cab => cab.CorpusId == c.Id),
                LessonCount = _db.Lessons.Count(l => l.CorpusId == c.Id)
            })
            .ToListAsync();

        return Ok(buildings);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var building = await _db.Corpus.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        return building is null
            ? NotFound(new { message = "Корпус не найден" })
            : Ok(new
            {
                Id = building.Id,
                NameCorpus = building.NameCorpus,
                Description = building.Description
            });
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{id:int}/dependencies")]
    public async Task<IActionResult> GetDependencies(int id)
    {
        var building = await _db.Corpus.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (building is null)
            return NotFound(new { message = "Корпус не найден" });

        return Ok(await CountDependenciesAsync(id));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CorpusRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.NameCorpus))
            return BadRequest(new { message = "Название корпуса обязательно" });

        var building = new Corpus
        {
            NameCorpus = request.NameCorpus.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim()
        };

        _db.Corpus.Add(building);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, new
        {
            Id = building.Id,
            NameCorpus = building.NameCorpus,
            Description = building.Description
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] CorpusRequest request)
    {
        var building = await _db.Corpus.FirstOrDefaultAsync(c => c.Id == id);
        if (building is null)
            return NotFound(new { message = "Корпус не найден" });

        if (string.IsNullOrWhiteSpace(request.NameCorpus))
            return BadRequest(new { message = "Название корпуса обязательно" });

        building.NameCorpus = request.NameCorpus.Trim();
        building.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        await _db.SaveChangesAsync();

        return Ok(new
        {
            Id = building.Id,
            NameCorpus = building.NameCorpus,
            Description = building.Description
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] bool cascade = false)
    {
        var building = await _db.Corpus.FirstOrDefaultAsync(c => c.Id == id);
        if (building is null)
            return NotFound(new { message = "Корпус не найден" });

        var dependencies = await CountDependenciesAsync(id);
        if (dependencies.Count > 0 && !cascade)
            return Conflict(dependencies);

        var groupIds = await _db.Groups.Where(g => g.CorpusId == id).Select(g => g.Id).ToListAsync();
        var lessonIds = await _db.Lessons.Where(l => l.CorpusId == id).Select(l => l.Id).ToListAsync();
        var cabinetIds = await _db.Cabinets.Where(c => c.CorpusId == id).Select(c => c.Id).ToListAsync();

        if (groupIds.Count > 0 || lessonIds.Count > 0 || cabinetIds.Count > 0)
        {
            var entries = await _db.ScheduleEntries
                .Where(e => groupIds.Contains(e.GroupId) ||
                            lessonIds.Contains(e.LessonId) ||
                            cabinetIds.Contains(e.CabinetId))
                .ToListAsync();
            _db.ScheduleEntries.RemoveRange(entries);
        }

        _db.Lessons.RemoveRange(await _db.Lessons.Where(l => l.CorpusId == id).ToListAsync());
        _db.Cabinets.RemoveRange(await _db.Cabinets.Where(c => c.CorpusId == id).ToListAsync());
        _db.Subgroups.RemoveRange(await _db.Subgroups
            .Where(s => _db.Groups
                .Where(g => g.CorpusId == id)
                .Select(g => g.Id)
                .Contains(s.GroupId))
            .ToListAsync());
        _db.Groups.RemoveRange(await _db.Groups.Where(g => g.CorpusId == id).ToListAsync());
        _db.Corpus.Remove(building);

        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<DependencyInfoDto> CountDependenciesAsync(int corpusId)
    {
        var groupIds = await _db.Groups.Where(g => g.CorpusId == corpusId).Select(g => g.Id).ToListAsync();
        var lessonIds = await _db.Lessons.Where(l => l.CorpusId == corpusId).Select(l => l.Id).ToListAsync();
        var cabinetIds = await _db.Cabinets.Where(c => c.CorpusId == corpusId).Select(c => c.Id).ToListAsync();

        var entries = await _db.ScheduleEntries.CountAsync(e =>
            groupIds.Contains(e.GroupId) ||
            lessonIds.Contains(e.LessonId) ||
            cabinetIds.Contains(e.CabinetId));

        return DependencyHelper.Build(
            ("групп", groupIds.Count),
            ("кабинетов", cabinetIds.Count),
            ("звонков", lessonIds.Count),
            ("уроков в расписании", entries));
    }
}
