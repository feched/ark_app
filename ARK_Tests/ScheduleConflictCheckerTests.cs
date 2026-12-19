using ARK_Domain.Entities;
using ARK_Domain.Services;

namespace ARK_Tests;

public class ScheduleConflictCheckerTests
{
    [Fact]
    public void FindConflicts_WhenSlotIsFree_ReturnsEmpty()
    {
        var existing = new[] { Entry(1, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30) };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 1, groupId: 10, teacherId: 20, cabinetId: 30, existing);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void FindConflicts_DetectsGroupOverlap()
    {
        var existing = new[] { Entry(1, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30) };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 2, groupId: 10, teacherId: 21, cabinetId: 31, existing);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(ScheduleConflictType.Group, conflict.Type);
        Assert.Equal(1, conflict.EntryId);
    }

    [Fact]
    public void FindConflicts_DetectsTeacherOverlap()
    {
        var existing = new[] { Entry(1, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30) };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 2, groupId: 11, teacherId: 20, cabinetId: 31, existing);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(ScheduleConflictType.Teacher, conflict.Type);
    }

    [Fact]
    public void FindConflicts_DetectsCabinetOverlap()
    {
        var existing = new[] { Entry(1, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30) };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 2, groupId: 11, teacherId: 21, cabinetId: 30, existing);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(ScheduleConflictType.Cabinet, conflict.Type);
    }

    [Fact]
    public void FindConflicts_ReportsEveryBusyResourceAtOnce()
    {
        var existing = new[] { Entry(1, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30) };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 2, groupId: 10, teacherId: 20, cabinetId: 30, existing);

        Assert.Equal(3, conflicts.Count);
        Assert.Contains(conflicts, c => c.Type == ScheduleConflictType.Group);
        Assert.Contains(conflicts, c => c.Type == ScheduleConflictType.Teacher);
        Assert.Contains(conflicts, c => c.Type == ScheduleConflictType.Cabinet);
    }

    [Fact]
    public void FindConflicts_IgnoresOtherDayOrLesson()
    {
        var existing = new[]
        {
            Entry(1, day: 2, lesson: 2, group: 10, teacher: 20, cabinet: 30),
            Entry(2, day: 3, lesson: 1, group: 10, teacher: 20, cabinet: 30)
        };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 2, groupId: 10, teacherId: 20, cabinetId: 30, existing);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void FindConflicts_OnUpdate_ExcludesTheEntryBeingMoved()
    {
        var existing = new[] { Entry(7, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30) };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            currentEntryId: 7, date: Day(3), lessonId: 2, groupId: 10, teacherId: 20, cabinetId: 30, existing);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void FindConflicts_OnUpdate_StillSeesOtherEntries()
    {
        var existing = new[]
        {
            Entry(7, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30),
            Entry(8, day: 3, lesson: 2, group: 11, teacher: 20, cabinet: 31)
        };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            currentEntryId: 7, date: Day(3), lessonId: 2, groupId: 10, teacherId: 20, cabinetId: 30, existing);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(ScheduleConflictType.Teacher, conflict.Type);
        Assert.Equal(8, conflict.EntryId);
    }

    [Fact]
    public void FindConflicts_DoesNotDuplicateTheSameResourceAndEntry()
    {
        // Группа, преподаватель и кабинет совпадают, но одна запись должна
        // дать не больше одного конфликта каждого типа.
        var existing = new[] { Entry(3, day: 5, lesson: 4, group: 10, teacher: 20, cabinet: 30) };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(5), lessonId: 4, groupId: 10, teacherId: 20, cabinetId: 30, existing);

        Assert.Equal(conflicts.Count, conflicts.Distinct().Count());
    }

    [Fact]
    public void FindConflicts_ParallelSubgroupsOfSameGroup_DoNotConflict()
    {
        var existing = new[]
        {
            Entry(1, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30, subgroup: 1)
        };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 2, groupId: 10,
            teacherId: 21, cabinetId: 31, subgroupId: 2, existing);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void FindConflicts_SameSubgroupOfSameGroup_Conflicts()
    {
        var existing = new[]
        {
            Entry(1, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30, subgroup: 1)
        };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 2, groupId: 10,
            teacherId: 21, cabinetId: 31, subgroupId: 1, existing);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(ScheduleConflictType.Group, conflict.Type);
    }

    [Fact]
    public void FindConflicts_WholeGroupAndSubgroup_Conflict()
    {
        var existing = new[]
        {
            Entry(1, day: 3, lesson: 2, group: 10, teacher: 20, cabinet: 30, subgroup: null)
        };

        var conflicts = ScheduleConflictChecker.FindConflicts(
            null, date: Day(3), lessonId: 2, groupId: 10,
            teacherId: 21, cabinetId: 31, subgroupId: 1, existing);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(ScheduleConflictType.Group, conflict.Type);
    }

    /// <summary>Дата дня недели в тестовой неделе (2026-11-30 — понедельник).</summary>
    private static DateOnly Day(int dayOfWeek) =>
        new DateOnly(2026, 11, 30).AddDays(dayOfWeek - 1);

    private static ScheduleEntry Entry(
        int id, int day, int lesson, int group, int teacher, int cabinet,
        int? subgroup = null) => new()
    {
        Id = id,
        Date = Day(day),
        DayOfWeek = day,
        LessonId = lesson,
        GroupId = group,
        SubgroupId = subgroup,
        TeacherId = teacher,
        CabinetId = cabinet
    };
}
