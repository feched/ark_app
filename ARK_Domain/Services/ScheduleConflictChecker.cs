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
/// Параллельные занятия разных подгрупп одной группы допустимы.
/// </summary>
public static class ScheduleConflictChecker
{
    public static IReadOnlyList<ScheduleConflict> FindConflicts(
        int? currentEntryId,
        DateOnly date,
        int lessonId,
        int groupId,
        int teacherId,
        int cabinetId,
        IEnumerable<ScheduleEntry> existingEntries) =>
        FindConflicts(
            currentEntryId,
            date,
            lessonId,
            groupId,
            teacherId,
            cabinetId,
            null,
            existingEntries);

    public static IReadOnlyList<ScheduleConflict> FindConflicts(
        int? currentEntryId,
        DateOnly date,
        int lessonId,
        int groupId,
        int teacherId,
        int cabinetId,
        int? subgroupId,
        IEnumerable<ScheduleEntry> existingEntries)
    {
        var conflicts = new List<ScheduleConflict>();

        foreach (var entry in existingEntries)
        {
            if (currentEntryId.HasValue && entry.Id == currentEntryId.Value)
                continue;

            if (entry.Date != date || entry.LessonId != lessonId)
                continue;

            // Групповой конфликт возникает, когда занятие всей группы
            // пересекается с любым другим занятием, либо когда две записи
            // относятся к одной и той же подгруппе.
            if (entry.GroupId == groupId && GroupSlotsOverlap(entry.SubgroupId, subgroupId))
                conflicts.Add(new ScheduleConflict(ScheduleConflictType.Group, entry.Id));

            if (entry.TeacherId == teacherId && !entry.ReplacementTeacherId.HasValue)
                conflicts.Add(new ScheduleConflict(ScheduleConflictType.Teacher, entry.Id));

            if (entry.ReplacementTeacherId == teacherId)
                conflicts.Add(new ScheduleConflict(ScheduleConflictType.Teacher, entry.Id));

            if (entry.CabinetId == cabinetId)
                conflicts.Add(new ScheduleConflict(ScheduleConflictType.Cabinet, entry.Id));
        }

        return conflicts
            .GroupBy(c => (c.Type, c.EntryId))
            .Select(g => g.First())
            .ToList();
    }

    /// <summary>
    /// Занятие без подгруппы занимает всю группу; занятия разных подгрупп
    /// могут идти параллельно.
    /// </summary>
    private static bool GroupSlotsOverlap(int? existingSubgroupId, int? requestedSubgroupId) =>
        existingSubgroupId is null ||
        requestedSubgroupId is null ||
        existingSubgroupId == requestedSubgroupId;
}
