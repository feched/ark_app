using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

// Справочники читаются без авторизации: они нужны публичному расписанию.
[AllowAnonymous]
[ApiController]
[Route("api/[controller]")]
public class LookupsController : ControllerBase
{
    private readonly AppDbContext _db;
    public LookupsController(AppDbContext db) { _db = db; }

    [HttpGet("corpuses")]
    public async Task<IActionResult> GetCorpuses() =>
        Ok(await _db.Corpus.Select(c => new { c.Id, c.NameCorpus }).ToListAsync());

    [HttpGet("courses")]
    public async Task<IActionResult> GetCourses() =>
        Ok(await _db.Courses.Select(c => new { c.Id, c.NameCourse }).ToListAsync());

    [HttpGet("specializations")]
    public async Task<IActionResult> GetSpecializations() =>
        Ok(await _db.Specializations.Select(s => new { s.Id, s.CodeSpecialization, s.NameSpecialization }).ToListAsync());
}
