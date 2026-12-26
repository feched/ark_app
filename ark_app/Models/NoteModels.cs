using System;

namespace ark_app.Models;

/// <summary>Уведомление преподавателя методисту (или администратору).</summary>
public class NoteDto
{
    public int Id { get; set; }
    public int? SenderId { get; set; }
    public string SenderName { get; set; } = string.Empty;
    public int? RecipientId { get; set; }
    public string RecipientName { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public bool IsRead { get; set; }

    /// <summary>0 — не прочитано, 1 — прочитано; в архиве не передаётся (null).</summary>
    public int? Status { get; set; }

    /// <summary>Подпись статуса; в архиве пустая — статус в архиве не показывается.</summary>
    public string StatusLabel { get; set; } = string.Empty;

    /// <summary>Показывать ли статус клиенту (false для архивных уведомлений).</summary>
    public bool ShowStatus { get; set; } = true;

    /// <summary>Уведомление выполнено и находится в архиве.</summary>
    public bool IsArchived { get; set; }

    public DateTime? CompletedAt { get; set; }
    public int? CompletedBy { get; set; }

    /// <summary>Тип уведомления: message или cancel_lesson.</summary>
    public string Kind { get; set; } = "message";
    public DateOnly? LessonDate { get; set; }
    public string? LessonNumber { get; set; }
    public string? GroupName { get; set; }

    public bool IsUnread => !IsRead;
    public string CreatedAtText => CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

    /// <summary>Текст статуса; в архивной секции (ShowStatus = false) скрыт.</summary>
    public string StatusText
    {
        get
        {
            if (!ShowStatus)
                return string.Empty;

            if (!string.IsNullOrWhiteSpace(StatusLabel))
                return StatusLabel;

            return IsRead ? "Прочитано" : "Не прочитано";
        }
    }

    /// <summary>Видимость бейджа статуса в карточке.</summary>
    public bool HasVisibleStatus => ShowStatus && !string.IsNullOrWhiteSpace(StatusText);

    /// <summary>Уведомление об отмене занятия.</summary>
    public bool IsCancelLesson => string.Equals(Kind, "cancel_lesson", StringComparison.OrdinalIgnoreCase);

    /// <summary>Контекст занятия для отмены (дата, пара, группа).</summary>
    public string LessonContextText
    {
        get
        {
            var parts = new System.Collections.Generic.List<string>();
            if (LessonDate.HasValue)
                parts.Add(LessonDate.Value.ToString("dd.MM.yyyy"));
            if (!string.IsNullOrWhiteSpace(LessonNumber))
                parts.Add($"{LessonNumber} пара");
            if (!string.IsNullOrWhiteSpace(GroupName))
                parts.Add($"группа {GroupName}");
            return string.Join(" · ", parts);
        }
    }

    public bool HasLessonContext => !string.IsNullOrWhiteSpace(LessonContextText);
    public string Preview => Text.Length <= 90 ? Text : Text[..90] + "…";
}

public class NoteRecipientDto
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
}

public class NoteInboxDto
{
    public int UnreadCount { get; set; }
    public int ArchivedCount { get; set; }
    public bool Archived { get; set; }
    public System.Collections.Generic.List<NoteDto> Notes { get; set; } = new();
}

/// <summary>Запрос на отправку уведомления (включая отмену занятия).</summary>
public class CreateNoteRequest
{
    public int RecipientId { get; set; }
    public string Text { get; set; } = string.Empty;
    public string? Kind { get; set; }
    public DateOnly? LessonDate { get; set; }
    public string? LessonNumber { get; set; }
    public string? GroupName { get; set; }
}
