using System;

namespace ark_app.Models;

/// <summary>Сообщение преподавателя методисту.</summary>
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

    public bool IsUnread => !IsRead;
    public string CreatedAtText => CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    public string StatusText => IsRead ? "Прочитано" : "Не прочитано";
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
    public System.Collections.Generic.List<NoteDto> Notes { get; set; } = new();
}
