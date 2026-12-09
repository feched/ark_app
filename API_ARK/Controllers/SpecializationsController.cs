using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Специализации (код и название). Чтение открыто для справочников,
/// изменение и удаление — только администратору.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class SpecializationsController : ControllerBase
{
    private readonly AppDbContext _db;

    public SpecializationsController(AppDbContext db)
    {
        _db = db;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await _db.Specializations
            .AsNoTracking()
            .OrderBy(s => s.CodeSpecialization)
            .ThenBy(s => s.NameSpecialization)
            .Select(s => new
            {
                s.Id,
                s.CodeSpecialization,
                s.NameSpecialization,
                s.ShortName
            })
            .ToListAsync());

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var specialization = await _db.Specializations
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id);

        return specialization is null
            ? NotFound(new { message = "Специализация не найдена" })
            : Ok(new
            {
                specialization.Id,
                specialization.CodeSpecialization,
                specialization.NameSpecialization,
                specialization.ShortName
            });
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{id:int}/dependencies")]
    public async Task<IActionResult> GetDependencies(int id)
    {
        var specialization = await _db.Specializations
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id);

        if (specialization is null)
            return NotFound(new { message = "Специализация не найдена" });

        return Ok(await CountDependenciesAsync(id));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SpecializationRequest request)
    {
        var error = await ValidateAsync(request, null);
        if (error is not null)
            return BadRequest(new { message = error });

        var specialization = new Specialization
        {
            CodeSpecialization = request.CodeSpecialization.Trim(),
            NameSpecialization = request.NameSpecialization.Trim(),
            ShortName = (request.ShortName ?? string.Empty).Trim()
        };

        _db.Specializations.Add(specialization);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, new
        {
            specialization.Id,
            specialization.CodeSpecialization,
            specialization.NameSpecialization,
            specialization.ShortName
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SpecializationRequest request)
    {
        var specialization = await _db.Specializations.FirstOrDefaultAsync(s => s.Id == id);
        if (specialization is null)
            return NotFound(new { message = "Специализация не найдена" });

        var error = await ValidateAsync(request, id);
        if (error is not null)
            return BadRequest(new { message = error });

        specialization.CodeSpecialization = request.CodeSpecialization.Trim();
        specialization.NameSpecialization = request.NameSpecialization.Trim();
        specialization.ShortName = (request.ShortName ?? string.Empty).Trim();
        await _db.SaveChangesAsync();

        return Ok(new
        {
            specialization.Id,
            specialization.CodeSpecialization,
            specialization.NameSpecialization,
            specialization.ShortName
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] bool cascade = false)
    {
        var specialization = await _db.Specializations.FirstOrDefaultAsync(s => s.Id == id);
        if (specialization is null)
            return NotFound(new { message = "Специализация не найдена" });

        var dependencies = await CountDependenciesAsync(id);
        if (dependencies.Count > 0 && !cascade)
            return Conflict(dependencies);

        await DeleteDependentsAsync(id);
        _db.Specializations.Remove(specialization);
        await _db.SaveChangesAsync();

        return NoContent();
    }

    private async Task<string?> ValidateAsync(SpecializationRequest request, int? excludedId)
    {
        if (string.IsNullOrWhiteSpace(request.CodeSpecialization))
            return "Код специализации обязателен";
        if (string.IsNullOrWhiteSpace(request.NameSpecialization))
            return "Название специализации обязательно";
        if ((request.ShortName ?? string.Empty).Trim().Length > 32)
            return "Сокращение специальности не должно превышать 32 символа";

        var code = request.CodeSpecialization.Trim();
        var duplicate = await _db.Specializations.AnyAsync(s =>
            s.CodeSpecialization == code &&
            (!excludedId.HasValue || s.Id != excludedId.Value));

        return duplicate ? "Специализация с таким кодом уже существует" : null;
    }

    private async Task<DependencyInfoDto> CountDependenciesAsync(int specializationId)
    {
        var groups = await _db.Groups.CountAsync(g => g.SpecializationId == specializationId);
        var curricula = await _db.Curricula.CountAsync(c => c.SpecializationId == specializationId);

        return DependencyHelper.Build(
            ("групп", groups),
            ("учебных планов", curricula));
    }

    private async Task DeleteDependentsAsync(int specializationId)
    {
        var groups = await _db.Groups
            .Where(g => g.SpecializationId == specializationId)
            .ToListAsync();

        if (groups.Count > 0)
        {
            var groupIds = groups.Select(g => g.Id).ToList();

            var subgroups = await _db.Subgroups
                .Where(s => groupIds.Contains(s.GroupId))
                .ToListAsync();
            _db.Subgroups.RemoveRange(subgroups);

            var entries = await _db.ScheduleEntries
                .Where(e => groupIds.Contains(e.GroupId))
                .ToListAsync();
            _db.ScheduleEntries.RemoveRange(entries);

            _db.Groups.RemoveRange(groups);
        }

        var curricula = await _db.Curricula
            .Where(c => c.SpecializationId == specializationId)
            .ToListAsync();

        if (curricula.Count == 0)
            return;

        var curriculumIds = curricula.Select(c => c.Id).ToList();
        var items = await _db.CurriculumItems
            .Where(i => curriculumIds.Contains(i.CurriculumId))
            .ToListAsync();

        if (items.Count > 0)
        {
            var itemIds = items.Select(i => i.Id).ToList();
            var loads = await _db.SemesterLoads
                .Where(load => itemIds.Contains(load.CurriculumItemId))
                .ToListAsync();

            _db.SemesterLoads.RemoveRange(loads);
            _db.CurriculumItems.RemoveRange(items);
        }

        _db.Curricula.RemoveRange(curricula);
    }
}
