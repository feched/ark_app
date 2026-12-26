using System.Globalization;
using API_ARK.DTOs;
using API_ARK.Services;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Звонки (время уроков), привязанные к корпусу.
/// Изменение и удаление — только администратору.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Methodologist,Admin")]
public class LessonTimesController : ControllerBase
{
    private static readonly string[] TimeFormats = { "HH:mm", "H:mm" };

    private readonly AppDbContext _db;

    public LessonTimesController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? corpusId)
    {
        var query = _db.Lessons
            .AsNoTracking()
            .Include(l => l.Corpus)
            .AsQueryable();

        if (corpusId.HasValue)
            query = query.Where(l => l.CorpusId == corpusId.Value);

        var lessons = await query
            .OrderBy(l => l.CorpusId)
            .ThenBy(l => l.NumberLesson)
            .ToListAsync();

        return Ok(lessons.Select(MapLesson));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var lesson = await _db.Lessons
            .AsNoTracking()
            .Include(l => l.Corpus)
            .FirstOrDefaultAsync(l => l.Id == id);

        return lesson is null
            ? NotFound(new { message = "Звонок не найден" })
            : Ok(MapLesson(lesson));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{id:int}/dependencies")]
    public async Task<IActionResult> GetDependencies(int id)
    {
        var lesson = await _db.Lessons.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id);
        if (lesson is null)
            return NotFound(new { message = "Звонок не найден" });

        var entries = await _db.ScheduleEntries.CountAsync(e => e.LessonId == id);
        return Ok(DependencyHelper.Build(("уроков в расписании", entries)));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] LessonTimeRequest request)
    {
        var error = await ValidateAsync(request, null);
        if (error is not null)
            return BadRequest(new { message = error });

        var lesson = new Lesson
        {
            CorpusId = request.CorpusId,
            NumberLesson = request.NumberLesson.Trim(),
            TimeStart = ParseTime(request.TimeStart),
            TimeEnd = ParseTime(request.TimeEnd)
        };

        _db.Lessons.Add(lesson);
        await _db.SaveChangesAsync();

        lesson.Corpus = await _db.Corpus.AsNoTracking().FirstAsync(c => c.Id == lesson.CorpusId);
        return StatusCode(StatusCodes.Status201Created, MapLesson(lesson));
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] LessonTimeRequest request)
    {
        var lesson = await _db.Lessons.FirstOrDefaultAsync(l => l.Id == id);
        if (lesson is null)
            return NotFound(new { message = "Звонок не найден" });

        var error = await ValidateAsync(request, id);
        if (error is not null)
            return BadRequest(new { message = error });

        lesson.CorpusId = request.CorpusId;
        lesson.NumberLesson = request.NumberLesson.Trim();
        lesson.TimeStart = ParseTime(request.TimeStart);
        lesson.TimeEnd = ParseTime(request.TimeEnd);
        await _db.SaveChangesAsync();

        lesson.Corpus = await _db.Corpus.AsNoTracking().FirstAsync(c => c.Id == lesson.CorpusId);
        return Ok(MapLesson(lesson));
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] bool cascade = false)
    {
        var lesson = await _db.Lessons.FirstOrDefaultAsync(l => l.Id == id);
        if (lesson is null)
            return NotFound(new { message = "Звонок не найден" });

        var entries = await _db.ScheduleEntries.CountAsync(e => e.LessonId == id);
        if (entries > 0 && !cascade)
            return Conflict(DependencyHelper.Build(("уроков в расписании", entries)));

        if (entries > 0)
        {
            var related = await _db.ScheduleEntries.Where(e => e.LessonId == id).ToListAsync();
            _db.ScheduleEntries.RemoveRange(related);
        }

        _db.Lessons.Remove(lesson);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string?> ValidateAsync(LessonTimeRequest request, int? excludedId)
    {
        if (request.CorpusId <= 0 || !await _db.Corpus.AnyAsync(c => c.Id == request.CorpusId))
            return "Корпус не найден";
        if (string.IsNullOrWhiteSpace(request.NumberLesson))
            return "Номер урока обязателен";
        if (!TryParseTime(request.TimeStart, out var start))
            return "Начало урока должно быть в формате HH:mm";
        if (!TryParseTime(request.TimeEnd, out var end))
            return "Окончание урока должно быть в формате HH:mm";
        if (end <= start)
            return "Окончание урока должно быть позже начала";

        var number = request.NumberLesson.Trim();
        var duplicate = await _db.Lessons.AnyAsync(l =>
            l.CorpusId == request.CorpusId &&
            l.NumberLesson == number &&
            (!excludedId.HasValue || l.Id != excludedId.Value));

        return duplicate ? "У корпуса уже есть звонок с таким номером" : null;
    }

    private static bool TryParseTime(string? value, out TimeOnly time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return TimeOnly.TryParseExact(value.Trim(), TimeFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out time);
    }

    private static TimeOnly ParseTime(string value) =>
        TimeOnly.ParseExact(value.Trim(), TimeFormats, CultureInfo.InvariantCulture);

    private static object MapLesson(Lesson lesson) => new
    {
        Id = lesson.Id,
        CorpusId = lesson.CorpusId,
        CorpusName = lesson.Corpus?.NameCorpus ?? string.Empty,
        NumberLesson = lesson.NumberLesson,
        TimeStart = lesson.TimeStart.ToString("HH:mm", CultureInfo.InvariantCulture),
        TimeEnd = lesson.TimeEnd.ToString("HH:mm", CultureInfo.InvariantCulture)
    };
}
