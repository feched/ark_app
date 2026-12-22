using System.Globalization;
using ARK_Domain.Services;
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

    /// <summary>Звонки выбранного корпуса для сетки расписания.</summary>
    [HttpGet("lessons")]
    public async Task<IActionResult> GetLessons([FromQuery] int corpusId)
    {
        var lessons = await _db.Lessons
            .AsNoTracking()
            .Where(l => l.CorpusId == corpusId)
            .OrderBy(l => l.NumberLesson)
            .ToListAsync();

        return Ok(lessons.Select(l => new
        {
            Id = l.Id,
            Number = int.TryParse(l.NumberLesson, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                ? number
                : 0,
            TimeStart = l.TimeStart.ToString("HH:mm", CultureInfo.InvariantCulture),
            TimeEnd = l.TimeEnd.ToString("HH:mm", CultureInfo.InvariantCulture)
        }));
    }

    /// <summary>
    /// Преподаватели для редактора расписания. Если передан
    /// <paramref name="disciplineId"/>, возвращаются преподаватели,
    /// закреплённые за этой дисциплиной, а также преподаватели без
    /// настроенной нагрузки — чтобы расписание можно было заполнить до
    /// настройки нагрузки. Преподаватель, закреплённый за другими
    /// дисциплинами, в список не попадает.
    /// Если передан <paramref name="groupId"/>, аналогично учитываются
    /// закреплённые за преподавателем специальности. Явное закрепление
    /// дисциплины в нагрузке важнее допуска по специальности: такой
    /// преподаватель остаётся в списке для групп любой специальности.
    /// </summary>
    /// <remarks>
    /// M14: при передаче <paramref name="subgroupId"/> или
    /// <paramref name="lessonType"/> возвращаются только преподаватели,
    /// явно закреплённые за этим видом занятия и подгруппой (теория — вся
    /// группа, практика с подгруппой — указанная подгруппа). Если таких
    /// закреплений нет, возвращается пустой список: редактор расписания
    /// показывает понятное сообщение вместо молчаливого пустого выбора.
    /// M15: <paramref name="semester"/> (1–12) дополнительно фильтрует
    /// закрепления по семестру; строки без семестра считаются общими для
    /// всех семестров. Без <paramref name="semester"/> возвращаются
    /// преподаватели всех семестров.
    /// </remarks>
    [HttpGet("teachers")]
    public async Task<IActionResult> GetTeachers(
        [FromQuery] int? disciplineId,
        [FromQuery] int? groupId,
        [FromQuery] int? subgroupId = null,
        [FromQuery] string? lessonType = null,
        [FromQuery] int? semester = null)
    {
        if (semester is < 1 or > 12)
            return BadRequest(new { message = "Некорректный номер семестра" });

        // M17: «Разговоры о важном» не имеют нагрузки — преподавателя
        // определяет закрепление классного руководителя за группой.
        if (disciplineId.HasValue)
        {
            var isRv = await _db.Disciplines
                .AsNoTracking()
                .Where(d => d.Id == disciplineId.Value)
                .Select(d => (bool?)d.IsRv)
                .FirstOrDefaultAsync();

            if (isRv == true)
            {
                var result = new List<object>();
                if (groupId.HasValue)
                {
                    var classTeacher = await _db.ClassTeachers
                        .AsNoTracking()
                        .Where(ct => ct.GroupId == groupId.Value)
                        .Select(ct => ct.Teacher)
                        .Where(t => t != null &&
                                    t.Role != null &&
                                    t.Role.NameRole == "Teacher")
                        .FirstOrDefaultAsync();

                    if (classTeacher is not null)
                    {
                        result.Add(new
                        {
                            Id = classTeacher.Id,
                            FullName = FormatTeacherName(classTeacher)
                        });
                    }
                }

                return Ok(result);
            }
        }

        var hasTypedFilter = subgroupId.HasValue || !string.IsNullOrWhiteSpace(lessonType);
        if (hasTypedFilter)
        {
            if (!disciplineId.HasValue)
                return BadRequest(new { message = "Выберите дисциплину" });

            var normalizedType = WorkloadLessonTypes.Normalize(lessonType);
            if (!string.IsNullOrWhiteSpace(lessonType) && normalizedType is null)
                return BadRequest(new { message = "Некорректный вид занятия" });

            normalizedType ??= subgroupId.HasValue
                ? WorkloadLessonTypes.Practice
                : WorkloadLessonTypes.Theory;

            var typeLessonsId = normalizedType == WorkloadLessonTypes.Theory
                ? WorkloadLessonTypes.TheoryId
                : WorkloadLessonTypes.PracticeId;

            var typedQuery = _db.Workloads
                .AsNoTracking()
                .Where(w => w.DisciplineId == disciplineId.Value &&
                            w.TeacherId != null &&
                            w.TypeLessonsId == typeLessonsId);

            if (normalizedType == WorkloadLessonTypes.Practice && subgroupId.HasValue)
                typedQuery = typedQuery.Where(w => w.SubgroupId == subgroupId.Value);
            else
                typedQuery = typedQuery.Where(w => w.SubgroupId == null);

            if (groupId.HasValue)
                typedQuery = typedQuery.Where(w =>
                    w.GroupId == null || w.GroupId == groupId.Value);

            if (semester.HasValue)
                typedQuery = typedQuery.Where(w =>
                    w.SemesterNumber == null || w.SemesterNumber == semester.Value);

            var typedTeacherIds = await typedQuery
                .Select(w => w.TeacherId!.Value)
                .Distinct()
                .ToListAsync();

            var typedTeachers = await _db.Users
                .AsNoTracking()
                .Where(u => u.Role != null &&
                            u.Role.NameRole == "Teacher" &&
                            typedTeacherIds.Contains(u.Id))
                .OrderBy(u => u.LastName)
                .ThenBy(u => u.FirstName)
                .ToListAsync();

            return Ok(typedTeachers.Select(u => new
            {
                Id = u.Id,
                FullName = FormatTeacherName(u)
            }));
        }

        var query = _db.Users
            .AsNoTracking()
            .Where(u => u.Role != null && u.Role.NameRole == "Teacher");

        List<int>? disciplineBoundTeacherIds = null;
        if (disciplineId.HasValue)
        {
            disciplineBoundTeacherIds = await _db.Workloads
                .AsNoTracking()
                .Where(w => w.DisciplineId == disciplineId.Value && w.TeacherId != null)
                .Select(w => w.TeacherId!.Value)
                .Distinct()
                .ToListAsync();

            var teachersWithAnyWorkload = await _db.Workloads
                .AsNoTracking()
                .Where(w => w.TeacherId != null)
                .Select(w => w.TeacherId!.Value)
                .Distinct()
                .ToListAsync();

            query = query.Where(u =>
                disciplineBoundTeacherIds.Contains(u.Id) ||
                !teachersWithAnyWorkload.Contains(u.Id));
        }

        if (groupId.HasValue)
        {
            var specializationId = await _db.Groups
                .AsNoTracking()
                .Where(g => g.Id == groupId.Value)
                .Select(g => (int?)g.SpecializationId)
                .FirstOrDefaultAsync();

            if (specializationId.HasValue)
            {
                var boundTeacherIds = await _db.TeacherSpecializations
                    .AsNoTracking()
                    .Where(ts => ts.SpecializationId == specializationId.Value)
                    .Select(ts => ts.TeacherId)
                    .Distinct()
                    .ToListAsync();

                var teachersWithAnySpecialization = await _db.TeacherSpecializations
                    .AsNoTracking()
                    .Select(ts => ts.TeacherId)
                    .Distinct()
                    .ToListAsync();

                var explicitlyBound = disciplineBoundTeacherIds ?? new List<int>();
                query = query.Where(u =>
                    boundTeacherIds.Contains(u.Id) ||
                    !teachersWithAnySpecialization.Contains(u.Id) ||
                    explicitlyBound.Contains(u.Id));
            }
        }

        var teachers = await query
            .OrderBy(u => u.LastName)
            .ThenBy(u => u.FirstName)
            .ToListAsync();

        return Ok(teachers.Select(u => new
        {
            Id = u.Id,
            FullName = FormatTeacherName(u)
        }));
    }

    /// <summary>Кабинеты корпуса (или все, если corpusId не задан).</summary>
    [HttpGet("cabinets")]
    public async Task<IActionResult> GetCabinets([FromQuery] int? corpusId)
    {
        var query = _db.Cabinets
            .AsNoTracking()
            .Include(c => c.Corpus)
            .Include(c => c.TypeCabinet)
            .AsQueryable();

        if (corpusId.HasValue)
            query = query.Where(c => c.CorpusId == corpusId.Value);

        var cabinets = await query
            .OrderBy(c => c.NumCab)
            .ToListAsync();

        return Ok(cabinets.Select(c => new
        {
            Id = c.Id,
            NumCab = c.NumCab,
            CorpusId = c.CorpusId,
            CorpusName = c.Corpus != null ? c.Corpus.NameCorpus : string.Empty,
            TypeName = c.TypeCabinet != null ? c.TypeCabinet.NameTypeCabinet : string.Empty
        }));
    }

    private static string FormatTeacherName(ARK_Domain.Entities.User user)
    {
        var initials = string.Join(" ", new[] { user.FirstName, user.Patronymic }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => $"{char.ToUpperInvariant(part![0])}."));

        // Сначала фамилия, затем инициалы: «Иванова Е. А.».
        var name = $"{user.LastName} {initials}".Trim();
        return string.IsNullOrWhiteSpace(name) ? user.Login : name;
    }
}
