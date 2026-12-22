using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ARK_Infrastructure.Services;

/// <summary>
/// Автоматический перевод учебных групп на следующий курс (M17).
/// Курс группы определяется по году набора и началу учебного года
/// (1 сентября): группа набора 2026 года с 1 сентября 2027 учится на
/// 2 курсе, её номер 102 меняется на 202 и т. д. Операция идемпотентна:
/// повторный запуск в том же учебном году ничего не меняет.
/// </summary>
public static class GroupProgressionService
{
    public const int MaxCourse = 4;

    /// <summary>1 сентября учебного года, к которому относится дата.</summary>
    public static DateOnly GetAcademicYearStart(DateOnly today)
    {
        var year = today.Month >= 9 ? today.Year : today.Year - 1;
        return new DateOnly(year, 9, 1);
    }

    /// <summary>
    /// Ожидаемый курс группы. Возвращает null, если группа уже выпустилась
    /// (курс больше <see cref="MaxCourse"/>) или год набора некорректен.
    /// </summary>
    public static int? CalculateExpectedCourse(DateTime yearAdmission, DateOnly academicYearStart)
    {
        var course = academicYearStart.Year - yearAdmission.Year + 1;
        return course is >= 1 and <= MaxCourse ? course : null;
    }

    /// <summary>
    /// Меняет первую цифру номера группы на номер курса: 102 → 202.
    /// Если цифр в номере нет, возвращает номер без изменений.
    /// </summary>
    public static string AdvanceGroupNumber(string numberGroup, int course)
    {
        if (string.IsNullOrEmpty(numberGroup) || course is < 1 or > 9)
            return numberGroup;

        var chars = numberGroup.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (!char.IsDigit(chars[i]))
                continue;

            chars[i] = (char)('0' + course);
            return new string(chars);
        }

        return numberGroup;
    }

    /// <summary>
    /// Переводит все группы, у которых курс отстаёт от учебного года,
    /// на следующий курс и возвращает количество изменённых групп.
    /// </summary>
    public static async Task<int> AdvanceAsync(
        AppDbContext db,
        DateOnly? today = null,
        CancellationToken cancellationToken = default)
    {
        var currentDate = today ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var academicYearStart = GetAcademicYearStart(currentDate);

        var courses = await db.Courses
            .OrderBy(c => c.Id)
            .ToListAsync(cancellationToken);
        if (courses.Count == 0)
            return 0;

        var courseNumbers = BuildCourseNumbers(courses);
        var groups = await db.Groups.ToListAsync(cancellationToken);

        var moves = new List<(Group Group, int Expected, Course Target)>();
        foreach (var group in groups)
        {
            var expected = CalculateExpectedCourse(group.YearAdmission, academicYearStart);
            if (expected is null)
                continue;

            var currentCourse = courseNumbers.GetValueOrDefault(group.CourseId);
            if (expected.Value <= currentCourse)
                continue;

            var target = courses.FirstOrDefault(c =>
                courseNumbers.GetValueOrDefault(c.Id) == expected.Value);
            if (target is null)
                continue;

            moves.Add((group, expected.Value, target));
        }

        // Сначала переводим старшие курсы: 202 → 302 должно произойти раньше,
        // чем 102 → 202, чтобы номера групп не пересекались.
        var moved = 0;
        foreach (var move in moves
                     .OrderByDescending(m => m.Expected)
                     .ThenByDescending(m => m.Group.Id))
        {
            move.Group.CourseId = move.Target.Id;
            move.Group.NumberGroup = AdvanceGroupNumber(move.Group.NumberGroup, move.Expected);
            moved++;
        }

        if (moved > 0)
            await db.SaveChangesAsync(cancellationToken);

        return moved;
    }

    private static Dictionary<int, int> BuildCourseNumbers(IReadOnlyList<Course> courses)
    {
        var map = new Dictionary<int, int>();
        for (var i = 0; i < courses.Count; i++)
        {
            map[courses[i].Id] = ParseCourseNumber(courses[i].NameCourse) ?? (i + 1);
        }

        return map;
    }

    private static int? ParseCourseNumber(string? nameCourse)
    {
        if (string.IsNullOrWhiteSpace(nameCourse))
            return null;

        foreach (var ch in nameCourse)
        {
            if (char.IsDigit(ch))
                return ch - '0';
        }

        return null;
    }
}
