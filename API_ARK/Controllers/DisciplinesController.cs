using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Methodologist,Admin")]
    public class DisciplinesController : ControllerBase
    {
        private readonly AppDbContext _db;
        public DisciplinesController(AppDbContext db) { _db = db; }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] string? search = null)
        {
            var disciplines = await _db.Disciplines
                .AsNoTracking()
                .OrderBy(d => d.NameDiscipline)
                .Select(d => new
                {
                    d.Id,
                    d.NameDiscipline,
                    d.IsRv,
                    CurriculumCount = _db.CurriculumItems.Count(i => i.DisciplineId == d.Id),
                    Code = _db.CurriculumItems
                        .Where(i => i.DisciplineId == d.Id && i.Code != null && i.Code != "")
                        .OrderBy(i => i.Code)
                        .Select(i => i.Code)
                        .FirstOrDefault(),
                    IsSubgrouped = _db.CurriculumItems
                        .Any(i => i.DisciplineId == d.Id && i.IsSubgrouped)
                })
                .ToListAsync();

            if (!string.IsNullOrWhiteSpace(search))
            {
                disciplines = disciplines
                    .Where(d => ARK_Domain.Services.SearchNormalizer.Matches(d.NameDiscipline, search) ||
                                ARK_Domain.Services.SearchNormalizer.Matches(d.Code, search))
                    .ToList();
            }

            return Ok(disciplines);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("{id:int}/dependencies")]
        public async Task<IActionResult> GetDependencies(int id)
        {
            var discipline = await _db.Disciplines.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
            if (discipline is null)
                return NotFound(new { message = "Дисциплина не найдена" });

            return Ok(await CountDependenciesAsync(id));
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] DisciplineRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.NameDiscipline))
                return BadRequest(new { message = "Название дисциплины обязательно" });

            var name = request.NameDiscipline.Trim();
            var normalized = name.ToLower();
            // Название сравниваем без учёта регистра и внешних пробелов.
            if (await _db.Disciplines.AnyAsync(d =>
                    d.NameDiscipline.Trim().ToLower() == normalized))
                return BadRequest(new { message = "Дисциплина с таким названием уже существует" });

            var discipline = new Discipline { NameDiscipline = name };
            _db.Disciplines.Add(discipline);
            await _db.SaveChangesAsync();
            return Ok(discipline);
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, [FromBody] DisciplineRequest request)
        {
            var discipline = await _db.Disciplines.FirstOrDefaultAsync(d => d.Id == id);
            if (discipline is null)
                return NotFound(new { message = "Дисциплина не найдена" });

            if (string.IsNullOrWhiteSpace(request.NameDiscipline))
                return BadRequest(new { message = "Название дисциплины обязательно" });

            var name = request.NameDiscipline.Trim();
            if (discipline.IsRv &&
                !string.Equals(discipline.NameDiscipline, name, StringComparison.Ordinal))
            {
                return BadRequest(new
                {
                    message = "Системную дисциплину «Разговоры о важном» нельзя переименовать"
                });
            }

            var normalized = name.ToLower();
            if (await _db.Disciplines.AnyAsync(d =>
                    d.NameDiscipline.Trim().ToLower() == normalized && d.Id != id))
                return BadRequest(new { message = "Дисциплина с таким названием уже существует" });

            discipline.NameDiscipline = name;
            await _db.SaveChangesAsync();
            return Ok(discipline);
        }

        [Authorize(Roles = "Admin")]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id, [FromQuery] bool cascade = false)
        {
            var discipline = await _db.Disciplines.FirstOrDefaultAsync(d => d.Id == id);
            if (discipline is null)
                return NotFound(new { message = "Дисциплина не найдена" });

            // «Разговоры о важном» — системная дисциплина, она должна
            // оставаться в справочнике для планирования часов преподавателей.
            if (discipline.IsRv)
            {
                return Conflict(new
                {
                    message = "Системную дисциплину «Разговоры о важном» нельзя удалить"
                });
            }

            // Дисциплину, которая используется в учебном плане, удалять нельзя:
            // иначе пострадает сам план. Сначала её нужно убрать из плана.
            var items = await _db.CurriculumItems
                .Where(i => i.DisciplineId == id)
                .ToListAsync();

            if (items.Count > 0)
            {
                return Conflict(new
                {
                    message =
                        $"Дисциплина «{discipline.NameDiscipline}» привязана к учебному плану " +
                        "и не может быть удалена. Сначала удалите её из учебного плана.",
                    curriculumItems = items.Count
                });
            }

            var entries = await _db.ScheduleEntries.Where(e => e.DisciplineId == id).ToListAsync();
            if (entries.Count > 0 && !cascade)
            {
                return Conflict(DependencyHelper.Build(
                    ("уроков в расписании", entries.Count)));
            }

            _db.ScheduleEntries.RemoveRange(entries);
            _db.Disciplines.Remove(discipline);
            await _db.SaveChangesAsync();
            return NoContent();
        }

        private async Task<DependencyInfoDto> CountDependenciesAsync(int disciplineId)
        {
            var entries = await _db.ScheduleEntries.CountAsync(e => e.DisciplineId == disciplineId);
            var items = await _db.CurriculumItems.CountAsync(i => i.DisciplineId == disciplineId);

            return DependencyHelper.Build(
                ("уроков в расписании", entries),
                ("строк учебных планов", items));
        }
    }
}
