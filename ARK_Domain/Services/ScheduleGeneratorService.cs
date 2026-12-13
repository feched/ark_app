using ARK_Domain.Entities;

namespace ARK_Domain.Services;

/// <summary>Сколько уроков нужно поставить по дисциплине.</summary>
public sealed record ScheduleDemand(int DisciplineId, int RequiredLessons);

/// <summary>Доступный слот сетки: звонок и его номер урока.</summary>
public sealed record ScheduleSlot(int LessonId, int LessonNumber);

/// <summary>Входные данные генератора черновика расписания.</summary>
public sealed record ScheduleGeneratorInput(
    int GroupId,
    int SemesterNumber,
    IReadOnlyList<ScheduleDemand> Demands,
    IReadOnlyList<ScheduleSlot> Slots,
    IReadOnlyList<int> TeacherIds,
    IReadOnlyList<int> CabinetIds,
    IReadOnlyList<ScheduleEntry> ExistingEntries,
    IReadOnlyDictionary<int, IReadOnlyList<int>>? TeacherIdsByDiscipline = null);

/// <summary>Дисциплина, которую не удалось расставить полностью.</summary>
public sealed record ScheduleGenerationFailure(
    int DisciplineId,
    int RequiredLessons,
    int PlacedLessons,
    string Reason);

/// <summary>Результат генерации: уроки в памяти и список неудач.</summary>
public sealed record ScheduleGenerationResult(
    IReadOnlyList<ScheduleEntry> GeneratedLessons,
    IReadOnlyList<ScheduleGenerationFailure> FailedLessons);

/// <summary>
/// Детерминированный генератор черновика недельного расписания.
///
/// Алгоритм не обращается к БД: получает учебный план, свободные ресурсы
/// и существующие уроки, а возвращает новые <see cref="ScheduleEntry"/>.
/// Каждый урок проверяется по группе, преподавателю и аудитории, поэтому
/// в результате нет накладок ни внутри черновика, ни с уже сохранёнными уроками.
/// </summary>
public static class ScheduleGeneratorService
{
    public const int FirstStudyDay = 1; // понедельник
    public const int LastStudyDay = 6;  // суббота
    public const int MaxLessonNumber = 8;

    private const string NoSlotsReason = "в сетке группы не осталось свободных слотов";
    private const string NoTeachersReason = "в системе нет преподавателей";
    private const string NoTeachersForDisciplineReason = "за дисциплиной не закреплён преподаватель";
    private const string NoCabinetsReason = "нет свободных аудиторий в корпусе";
    private const string NoTeacherWindowReason = "нет свободного окна у преподавателя";
    private const string NoBellsReason = "в корпусе не настроены звонки";

    public static ScheduleGenerationResult Generate(ScheduleGeneratorInput input)
    {
        var generated = new List<ScheduleEntry>();
        var failures = new List<ScheduleGenerationFailure>();

        var slots = input.Slots
            .Where(s => s.LessonNumber is >= 1 and <= MaxLessonNumber)
            .GroupBy(s => s.LessonId)
            .Select(g => g.First())
            .OrderBy(s => s.LessonNumber)
            .ThenBy(s => s.LessonId)
            .ToList();

        var demands = input.Demands
            .Where(d => d.RequiredLessons > 0)
            .ToList();

        if (demands.Count == 0)
            return new ScheduleGenerationResult(generated, failures);

        if (slots.Count == 0)
            return FailAll(demands, NoBellsReason);

        if (input.TeacherIds.Count == 0)
            return FailAll(demands, NoTeachersReason);

        if (input.CabinetIds.Count == 0)
            return FailAll(demands, NoCabinetsReason);

        // Кандидаты обходим по номеру урока, а внутри номера — по дням.
        // Так один урок не «забивает» весь понедельник: дисциплина
        // распределяется по разным дням недели.
        var candidates = slots
            .SelectMany(slot => Enumerable.Range(FirstStudyDay, LastStudyDay - FirstStudyDay + 1)
                .Select(day => (Day: day, Slot: slot)))
            .ToList();

        var busyGroup = new HashSet<(int Day, int LessonId)>();
        var busyTeacher = new HashSet<(int TeacherId, int Day, int LessonId)>();
        var busyCabinet = new HashSet<(int CabinetId, int Day, int LessonId)>();

        foreach (var entry in input.ExistingEntries)
        {
            var key = (entry.DayOfWeek, entry.LessonId);

            if (entry.GroupId == input.GroupId)
                busyGroup.Add(key);

            busyTeacher.Add((entry.TeacherId, entry.DayOfWeek, entry.LessonId));
            busyCabinet.Add((entry.CabinetId, entry.DayOfWeek, entry.LessonId));
        }

        for (var index = 0; index < demands.Count; index++)
        {
            var demand = demands[index];
            var placed = 0;
            int? preferredTeacher = null;

            var demandTeacherIds = input.TeacherIdsByDiscipline is not null &&
                                   input.TeacherIdsByDiscipline.TryGetValue(
                                       demand.DisciplineId, out var mappedTeachers)
                ? mappedTeachers
                : input.TeacherIds;

            if (demandTeacherIds.Count == 0)
            {
                failures.Add(new ScheduleGenerationFailure(
                    demand.DisciplineId,
                    demand.RequiredLessons,
                    0,
                    NoTeachersForDisciplineReason));
                continue;
            }

            var teacherOrder = BuildTeacherOrder(demandTeacherIds, index);

            for (var lesson = 0; lesson < demand.RequiredLessons; lesson++)
            {
                if (!TryPlaceLesson(
                        input, demand, candidates, teacherOrder, preferredTeacher,
                        busyGroup, busyTeacher, busyCabinet,
                        out var entry, out var teacherId))
                {
                    break;
                }

                preferredTeacher = teacherId;
                generated.Add(entry!);
                placed++;
            }

            if (placed < demand.RequiredLessons)
            {
                failures.Add(new ScheduleGenerationFailure(
                    demand.DisciplineId,
                    demand.RequiredLessons,
                    placed,
                    DescribeFailure(input, candidates, teacherOrder, busyGroup, busyCabinet)));
            }
        }

        return new ScheduleGenerationResult(generated, failures);
    }

    private static bool TryPlaceLesson(
        ScheduleGeneratorInput input,
        ScheduleDemand demand,
        IReadOnlyList<(int Day, ScheduleSlot Slot)> candidates,
        IReadOnlyList<int> teacherOrder,
        int? preferredTeacher,
        HashSet<(int Day, int LessonId)> busyGroup,
        HashSet<(int TeacherId, int Day, int LessonId)> busyTeacher,
        HashSet<(int CabinetId, int Day, int LessonId)> busyCabinet,
        out ScheduleEntry? entry,
        out int teacherId)
    {
        entry = null;
        teacherId = 0;

        var orderedTeachers = preferredTeacher.HasValue
            ? teacherOrder.Where(t => t == preferredTeacher.Value)
                .Concat(teacherOrder.Where(t => t != preferredTeacher.Value))
                .ToList()
            : teacherOrder;

        foreach (var teacher in orderedTeachers)
        {
            foreach (var (day, slot) in candidates)
            {
                if (busyGroup.Contains((day, slot.LessonId)))
                    continue;

                if (busyTeacher.Contains((teacher, day, slot.LessonId)))
                    continue;

                var cabinet = input.CabinetIds
                    .FirstOrDefault(id => !busyCabinet.Contains((id, day, slot.LessonId)));

                if (cabinet == 0)
                    continue;

                entry = new ScheduleEntry
                {
                    DayOfWeek = day,
                    LessonId = slot.LessonId,
                    GroupId = input.GroupId,
                    TeacherId = teacher,
                    CabinetId = cabinet,
                    DisciplineId = demand.DisciplineId,
                    SemesterNumber = input.SemesterNumber,
                    CreatedAt = DateTime.UtcNow
                };

                teacherId = teacher;
                busyGroup.Add((day, slot.LessonId));
                busyTeacher.Add((teacher, day, slot.LessonId));
                busyCabinet.Add((cabinet, day, slot.LessonId));
                return true;
            }
        }

        return false;
    }

    private static List<int> BuildTeacherOrder(IReadOnlyList<int> teacherIds, int disciplineIndex)
    {
        var start = disciplineIndex % teacherIds.Count;
        return teacherIds
            .Skip(start)
            .Concat(teacherIds.Take(start))
            .ToList();
    }

    private static string DescribeFailure(
        ScheduleGeneratorInput input,
        IReadOnlyList<(int Day, ScheduleSlot Slot)> candidates,
        IReadOnlyList<int> teacherOrder,
        HashSet<(int Day, int LessonId)> busyGroup,
        HashSet<(int CabinetId, int Day, int LessonId)> busyCabinet)
    {
        var freeGroupSlots = candidates
            .Where(c => !busyGroup.Contains((c.Day, c.Slot.LessonId)))
            .ToList();

        if (freeGroupSlots.Count == 0)
            return NoSlotsReason;

        var hasCabinet = freeGroupSlots.Any(c => input.CabinetIds.Any(
            id => !busyCabinet.Contains((id, c.Day, c.Slot.LessonId))));

        if (!hasCabinet)
            return NoCabinetsReason;

        return NoTeacherWindowReason;
    }

    private static ScheduleGenerationResult FailAll(
        IReadOnlyList<ScheduleDemand> demands,
        string reason) =>
        new(
            Array.Empty<ScheduleEntry>(),
            demands.Select(d => new ScheduleGenerationFailure(
                d.DisciplineId,
                d.RequiredLessons,
                0,
                reason)).ToList());
}
