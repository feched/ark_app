using System.Collections.Generic;
using System.Linq;
using ARK_Domain.Entities;

namespace ARK_Domain.Services;

public enum ScheduleConflictType
{
    Group,
    Teacher,
    Cabinet
}

/// <summary>Конфликт: тип занятого ресурса и запись, с которой он пересекается.</summary>
public sealed record ScheduleConflict(ScheduleConflictType Type, int EntryId);

/// <summary>
/// Чистая проверка накладок: один и тот же урок не может одновременно
/// идти у одной группы, у одного преподавателя или в одном кабинете.
/// </summary>
public static class ScheduleConflictChecker
{
    public static IReadOnlyList<ScheduleConflict> FindConflicts(
        int? currentEntryId,
        int dayOfWeek,
        int lessonId,
        int groupId,
        int teacherId,
        int cabinetId,
        IEnumerable<ScheduleEntry> existingEntries)
    {
        var conflicts = new List<ScheduleConflict>();

        foreach (var entry in existingEntries)
        {
            if (currentEntryId.HasValue && entry.Id == currentEntryId.Value)
                continue;

            if (entry.DayOfWeek != dayOfWeek || entry.LessonId != lessonId)
                continue;

            if (entry.GroupId == groupId)
                conflicts.Add(new ScheduleConflict(ScheduleConflictType.Group, entry.Id));

            if (entry.TeacherId == teacherId)
                conflicts.Add(new ScheduleConflict(ScheduleConflictType.Teacher, entry.Id));

            if (entry.CabinetId == cabinetId)
                conflicts.Add(new ScheduleConflict(ScheduleConflictType.Cabinet, entry.Id));
        }

        return conflicts
            .GroupBy(c => (c.Type, c.EntryId))
            .Select(g => g.First())
            .ToList();
    }
}
