using ARK_Domain.Entities;
using ARK_Domain.Services;

namespace ARK_Tests;

public class ScheduleGeneratorServiceTests
{
    private const int GroupId = 10;
    private const int Semester = 1;

    [Fact]
    public void Generate_RespectsDemandAndDoesNotClashWithResources()
    {
        var result = ScheduleGeneratorService.Generate(Input(
            demands: new[]
            {
                new ScheduleDemand(1, 3),
                new ScheduleDemand(2, 2)
            },
            slots: new[]
            {
                new ScheduleSlot(101, 1),
                new ScheduleSlot(102, 2)
            },
            teachers: new[] { 7 },
            cabinets: new[] { 21, 22 }));

        Assert.Empty(result.FailedLessons);
        Assert.Equal(5, result.GeneratedLessons.Count);
        Assert.Equal(3, result.GeneratedLessons.Count(e => e.DisciplineId == 1));
        Assert.Equal(2, result.GeneratedLessons.Count(e => e.DisciplineId == 2));

        Assert.Equal(
            result.GeneratedLessons.Count,
            result.GeneratedLessons.Select(e => (e.DayOfWeek, e.LessonId)).Distinct().Count());
        Assert.Equal(
            result.GeneratedLessons.Count,
            result.GeneratedLessons.Select(e => (e.DayOfWeek, e.LessonId, e.CabinetId)).Distinct().Count());
        Assert.All(result.GeneratedLessons, e =>
        {
            Assert.Equal(GroupId, e.GroupId);
            Assert.Equal(Semester, e.SemesterNumber);
        });
    }

    [Fact]
    public void Generate_DoesNotUseSlotsOccupiedByOtherGroups()
    {
        var occupied = new ScheduleEntry
        {
            Id = 1,
            DayOfWeek = 1,
            LessonId = 101,
            GroupId = 99,
            TeacherId = 7,
            CabinetId = 21,
            DisciplineId = 3,
            SemesterNumber = Semester
        };

        var result = ScheduleGeneratorService.Generate(Input(
            demands: new[] { new ScheduleDemand(1, 1) },
            slots: new[] { new ScheduleSlot(101, 1) },
            teachers: new[] { 7 },
            cabinets: new[] { 21, 22 },
            existing: new[] { occupied }));

        var lesson = Assert.Single(result.GeneratedLessons);
        Assert.False(lesson.DayOfWeek == occupied.DayOfWeek &&
                     lesson.LessonId == occupied.LessonId);
    }

    [Fact]
    public void Generate_WhenAllSlotsAreBusy_ReportsFailureWithReason()
    {
        var slots = Enumerable.Range(1, 8)
            .Select(n => new ScheduleSlot(100 + n, n))
            .ToList();

        var existing = (from day in Enumerable.Range(1, 6)
                        from slot in slots
                        select new ScheduleEntry
                        {
                            DayOfWeek = day,
                            LessonId = slot.LessonId,
                            GroupId = GroupId,
                            TeacherId = 7,
                            CabinetId = 21,
                            DisciplineId = 1,
                            SemesterNumber = Semester
                        }).ToList();

        var result = ScheduleGeneratorService.Generate(Input(
            demands: new[] { new ScheduleDemand(1, 1) },
            slots: slots,
            teachers: new[] { 7 },
            cabinets: new[] { 21 },
            existing: existing));

        Assert.Empty(result.GeneratedLessons);
        var failure = Assert.Single(result.FailedLessons);
        Assert.Equal(0, failure.PlacedLessons);
        Assert.Contains("не осталось свободных слотов", failure.Reason);
    }

    [Fact]
    public void Generate_WithoutCabinets_ReportsFailureWithReason()
    {
        var result = ScheduleGeneratorService.Generate(Input(
            demands: new[] { new ScheduleDemand(1, 2) },
            slots: new[] { new ScheduleSlot(101, 1) },
            teachers: new[] { 7 },
            cabinets: Array.Empty<int>()));

        Assert.Empty(result.GeneratedLessons);
        var failure = Assert.Single(result.FailedLessons);
        Assert.Equal(2, failure.RequiredLessons);
        Assert.Equal(0, failure.PlacedLessons);
        Assert.Contains("аудитори", failure.Reason);
    }

    [Fact]
    public void Generate_RespectsDisciplineTeacherBindings()
    {
        var result = ScheduleGeneratorService.Generate(Input(
            demands: new[] { new ScheduleDemand(1, 3), new ScheduleDemand(2, 2) },
            slots: new[]
            {
                new ScheduleSlot(101, 1),
                new ScheduleSlot(102, 2),
                new ScheduleSlot(103, 3)
            },
            teachers: new[] { 7, 8, 9 },
            cabinets: new[] { 21 },
            teachersByDiscipline: new Dictionary<int, IReadOnlyList<int>>
            {
                [1] = new[] { 7 },
                [2] = new[] { 8 }
            }));

        Assert.Empty(result.FailedLessons);
        Assert.All(
            result.GeneratedLessons.Where(e => e.DisciplineId == 1),
            e => Assert.Equal(7, e.TeacherId));
        Assert.All(
            result.GeneratedLessons.Where(e => e.DisciplineId == 2),
            e => Assert.Equal(8, e.TeacherId));
    }

    [Fact]
    public void Generate_ReportsDisciplineWithoutTeacher()
    {
        var result = ScheduleGeneratorService.Generate(Input(
            demands: new[] { new ScheduleDemand(1, 1) },
            slots: new[] { new ScheduleSlot(101, 1) },
            teachers: new[] { 7 },
            cabinets: new[] { 21 },
            teachersByDiscipline: new Dictionary<int, IReadOnlyList<int>>
            {
                [1] = Array.Empty<int>()
            }));

        Assert.Empty(result.GeneratedLessons);
        var failure = Assert.Single(result.FailedLessons);
        Assert.Contains("не закреплён", failure.Reason);
    }

    [Fact]
    public void Generate_PartiallyPlacesDisciplineAndReportsRemaining()
    {
        // Один звонок даёт шесть слотов (по дням). Седьмой урок ставить некуда.
        var result = ScheduleGeneratorService.Generate(Input(
            demands: new[] { new ScheduleDemand(1, 7) },
            slots: new[] { new ScheduleSlot(101, 1) },
            teachers: new[] { 7 },
            cabinets: new[] { 21 }));

        Assert.Equal(6, result.GeneratedLessons.Count);
        var failure = Assert.Single(result.FailedLessons);
        Assert.Equal(7, failure.RequiredLessons);
        Assert.Equal(6, failure.PlacedLessons);
        Assert.Contains("не осталось свободных слотов", failure.Reason);
    }

    private static ScheduleGeneratorInput Input(
        IReadOnlyList<ScheduleDemand> demands,
        IReadOnlyList<ScheduleSlot> slots,
        IReadOnlyList<int> teachers,
        IReadOnlyList<int> cabinets,
        IReadOnlyList<ScheduleEntry>? existing = null,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? teachersByDiscipline = null) =>
        new(
            GroupId,
            Semester,
            demands,
            slots,
            teachers,
            cabinets,
            existing ?? Array.Empty<ScheduleEntry>(),
            teachersByDiscipline);
}
