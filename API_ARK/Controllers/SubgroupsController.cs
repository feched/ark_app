using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Подгруппы учебных групп. Чтение открыто, изменение — только администратору.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class SubgroupsController : ControllerBase
{
    private readonly AppDbContext _db;

    public SubgroupsController(AppDbContext db)
    {
        _db = db;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? groupId)
    {
        var query = _db.Subgroups
            .AsNoTracking()
            .Include(s => s.Group)
            .AsQueryable();

        if (groupId.HasValue)
            query = query.Where(s => s.GroupId == groupId.Value);

        var subgroups = await query
            .OrderBy(s => s.Group!.NumberGroup)
            .ThenBy(s => s.NumberSubgroup)
            .Select(s => new
            {
                s.Id,
                s.GroupId,
                GroupNumber = s.Group != null ? s.Group.NumberGroup : string.Empty,
                s.NumberSubgroup
            })
            .ToListAsync();

        return Ok(subgroups);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var subgroup = await _db.Subgroups
            .AsNoTracking()
            .Include(s => s.Group)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (subgroup is null)
            return NotFound(new { message = "Подгруппа не найдена" });

        return Ok(new
        {
            subgroup.Id,
            subgroup.GroupId,
            GroupNumber = subgroup.Group?.NumberGroup ?? string.Empty,
            subgroup.NumberSubgroup
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{id:int}/dependencies")]
    public async Task<IActionResult> GetDependencies(int id)
    {
        var exists = await _db.Subgroups.AsNoTracking().AnyAsync(s => s.Id == id);
        if (!exists)
            return NotFound(new { message = "Подгруппа не найдена" });

        // В текущем модуле расписания подгруппы ещё не используются,
        // поэтому связанных записей нет. Контракт сохранён для единого UX.
        return Ok(DependencyHelper.Build());
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SubgroupRequest request)
    {
        var error = await ValidateAsync(request, null);
        if (error is not null)
            return BadRequest(new { message = error });

        var subgroup = new Subgroup
        {
            GroupId = request.GroupId,
            NumberSubgroup = request.NumberSubgroup.Trim()
        };

        _db.Subgroups.Add(subgroup);
        await _db.SaveChangesAsync();

        var groupNumber = await _db.Groups
            .Where(g => g.Id == subgroup.GroupId)
            .Select(g => g.NumberGroup)
            .FirstAsync();

        return StatusCode(StatusCodes.Status201Created, new
        {
            subgroup.Id,
            subgroup.GroupId,
            GroupNumber = groupNumber,
            subgroup.NumberSubgroup
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SubgroupRequest request)
    {
        var subgroup = await _db.Subgroups.FirstOrDefaultAsync(s => s.Id == id);
        if (subgroup is null)
            return NotFound(new { message = "Подгруппа не найдена" });

        var error = await ValidateAsync(request, id);
        if (error is not null)
            return BadRequest(new { message = error });

        subgroup.GroupId = request.GroupId;
        subgroup.NumberSubgroup = request.NumberSubgroup.Trim();
        await _db.SaveChangesAsync();

        var groupNumber = await _db.Groups
            .Where(g => g.Id == subgroup.GroupId)
            .Select(g => g.NumberGroup)
            .FirstAsync();

        return Ok(new
        {
            subgroup.Id,
            subgroup.GroupId,
            GroupNumber = groupNumber,
            subgroup.NumberSubgroup
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] bool cascade = false)
    {
        var subgroup = await _db.Subgroups.FirstOrDefaultAsync(s => s.Id == id);
        if (subgroup is null)
            return NotFound(new { message = "Подгруппа не найдена" });

        _db.Subgroups.Remove(subgroup);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string?> ValidateAsync(SubgroupRequest request, int? excludedId)
    {
        if (request.GroupId <= 0 ||
            !await _db.Groups.AnyAsync(g => g.Id == request.GroupId))
        {
            return "Группа не найдена";
        }

        if (string.IsNullOrWhiteSpace(request.NumberSubgroup))
            return "Номер подгруппы обязателен";

        var number = request.NumberSubgroup.Trim();
        var duplicate = await _db.Subgroups.AnyAsync(s =>
            s.GroupId == request.GroupId &&
            s.NumberSubgroup == number &&
            (!excludedId.HasValue || s.Id != excludedId.Value));

        return duplicate ? "Подгруппа с таким номером уже существует в группе" : null;
    }
}
