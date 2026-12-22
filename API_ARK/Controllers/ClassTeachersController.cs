using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers
{
    /// <summary>
    /// Классные руководители групп (M17). Закрепление преподавателя за группой
    /// в роли классного руководителя — маркер для дисциплины «Разговоры о
    /// важном»: только классный руководитель может вести её у группы.
    /// </summary>
    [ApiController]
    [Route("api/class-teachers")]
    [Authorize(Roles = "Methodologist,Admin")]
    public class ClassTeachersController : ControllerBase
    {
        private readonly AppDbContext _db;

        public ClassTeachersController(AppDbContext db)
        {
            _db = db;
        }

        /// <summary>Все группы с их классными руководителями.</summary>
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var groups = await _db.Groups
                .AsNoTracking()
                .Include(g => g.Course)
                .Include(g => g.Specialization)
                .OrderBy(g => g.NumberGroup)
                .ToListAsync();

            var assignments = await _db.ClassTeachers
                .AsNoTracking()
                .Include(ct => ct.Teacher)
                .ToListAsync();

            var byGroup = assignments
                .GroupBy(a => a.GroupId)
                .ToDictionary(g => g.Key, g => g.First().Teacher);

            return Ok(groups.Select(g =>
            {
                var teacher = byGroup.GetValueOrDefault(g.Id);
                return new ClassTeacherDto
                {
                    GroupId = g.Id,
                    NumberGroup = g.NumberGroup,
                    CourseName = g.Course?.NameCourse ?? string.Empty,
                    SpecializationName = g.Specialization?.NameSpecialization ?? string.Empty,
                    TeacherId = teacher?.Id,
                    TeacherName = teacher is null ? null : FormatTeacherName(teacher)
                };
            }));
        }

        /// <summary>Назначает классного руководителя группе (заменяет прежнего).</summary>
        [HttpPut("{groupId:int}")]
        public async Task<IActionResult> Assign(int groupId, [FromBody] ClassTeacherRequest request)
        {
            var group = await _db.Groups
                .AsNoTracking()
                .Include(g => g.Course)
                .Include(g => g.Specialization)
                .FirstOrDefaultAsync(g => g.Id == groupId);
            if (group is null)
                return NotFound(new { message = "Группа не найдена" });

            var teacher = await _db.Users
                .AsNoTracking()
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Id == request.TeacherId);
            if (teacher is null)
                return NotFound(new { message = "Преподаватель не найден" });

            if (!string.Equals(teacher.Role?.NameRole, "Teacher", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Классным руководителем может быть только преподаватель" });

            var assignment = await _db.ClassTeachers
                .FirstOrDefaultAsync(ct => ct.GroupId == groupId);

            if (assignment is null)
            {
                assignment = new ClassTeacher { GroupId = groupId, TeacherId = teacher.Id };
                _db.ClassTeachers.Add(assignment);
            }
            else
            {
                assignment.TeacherId = teacher.Id;
            }

            await _db.SaveChangesAsync();

            return Ok(new ClassTeacherDto
            {
                GroupId = group.Id,
                NumberGroup = group.NumberGroup,
                CourseName = group.Course?.NameCourse ?? string.Empty,
                SpecializationName = group.Specialization?.NameSpecialization ?? string.Empty,
                TeacherId = teacher.Id,
                TeacherName = FormatTeacherName(teacher)
            });
        }

        /// <summary>Снимает классного руководителя с группы.</summary>
        [HttpDelete("{groupId:int}")]
        public async Task<IActionResult> Unassign(int groupId)
        {
            if (!await _db.Groups.AnyAsync(g => g.Id == groupId))
                return NotFound(new { message = "Группа не найдена" });

            var assignment = await _db.ClassTeachers
                .FirstOrDefaultAsync(ct => ct.GroupId == groupId);
            if (assignment is not null)
            {
                _db.ClassTeachers.Remove(assignment);
                await _db.SaveChangesAsync();
            }

            return NoContent();
        }

        private static string FormatTeacherName(User user)
        {
            var parts = new[] { user.LastName, user.FirstName, user.Patronymic }
                .Where(part => !string.IsNullOrWhiteSpace(part));
            var name = string.Join(" ", parts);
            return string.IsNullOrWhiteSpace(name) ? user.Login : name;
        }
    }
}
