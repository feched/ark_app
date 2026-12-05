using API_ARK.DTOs;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

[ApiController]
[Route("api/[controller]")]
public class GroupsController : ControllerBase
{
    private readonly AppDbContext _db;

    public GroupsController(AppDbContext db)
    {
        _db = db;
    }

    // Список групп нужен и публичному расписанию, поэтому чтение открыто.
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetGroups([FromQuery] int? corpusId)
    {
        var query = _db.Groups.AsNoTracking().AsQueryable();

        if (corpusId.HasValue)
            query = query.Where(g => g.CorpusId == corpusId.Value);

        var groups = await query
            .OrderBy(g => g.NumberGroup)
            .Select(g => new
            {
                Id = g.Id,
                NumberGroup = g.NumberGroup,
                CorpusId = g.CorpusId,
                CourseId = g.CourseId,
                CourseName = g.Course != null ? g.Course.NameCourse : string.Empty,
                SpecializationName = g.Specialization != null ? g.Specialization.NameSpecialization : string.Empty
            })
            .ToListAsync();

        return Ok(groups);
    }

    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPost]
    public async Task<IActionResult> CreateGroup([FromBody] CreateGroupRequest request)
    {
        try
        {
            var newGroup = new ARK_Domain.Entities.Group
            {
                NumberGroup = request.NumberGroup,
                CorpusId = request.CorpusId,
                SpecializationId = request.SpecializationId,
                CourseId = request.CourseId,
                YearAdmission = DateTime.UtcNow // Упрощенно берем текущую дату
            };

            _db.Groups.Add(newGroup);
            await _db.SaveChangesAsync();

            return Ok(new { message = "Группа успешно создана", id = newGroup.Id });
        }
        catch (Exception ex)
        {
            // Возвращаем 400 и текст ошибки, чтобы клиент его увидел
            return BadRequest(new { message = ex.Message, inner = ex.InnerException?.Message });
        }
    }
}
