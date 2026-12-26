using System;

namespace API_ARK.DTOs
{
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

        /// <summary>Совместимость: уведомление прочитано или выполнено (статус >= 1).</summary>
        public bool IsRead { get; set; }

        /// <summary>
        /// Статус для активных уведомлений: 0 — не прочитано, 1 — прочитано.
        /// Для архивных (выполненных) не передаётся (null) — в архиве статус не показывается.
        /// </summary>
        public int? Status { get; set; }

        /// <summary>Текстовая подпись статуса для активных уведомлений; в архиве пустая.</summary>
        public string StatusLabel { get; set; } = string.Empty;

        /// <summary>Показывать ли статус клиенту (false для архива).</summary>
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
    }

    /// <summary>
    /// Запрос преподавателя на отправку уведомления методисту.
    /// Поля контекста отмены занятия необязательны — старая форма запроса
    /// (RecipientId + Text) продолжает работать.
    /// </summary>
    public class CreateNoteRequest
    {
        public int RecipientId { get; set; }
        public string Text { get; set; } = string.Empty;

        /// <summary>message (по умолчанию) или cancel_lesson.</summary>
        public string? Kind { get; set; }
        public DateOnly? LessonDate { get; set; }
        public string? LessonNumber { get; set; }
        public string? GroupName { get; set; }
    }

    /// <summary>Получатель сообщения — методист.</summary>
    public class NoteRecipientDto
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
    }

    public class NoteInboxDto
    {
        /// <summary>Непрочитанные активные уведомления.</summary>
        public int UnreadCount { get; set; }

        /// <summary>Количество выполненных (архивных) уведомлений.</summary>
        public int ArchivedCount { get; set; }

        /// <summary>Запрошена ли архивная секция.</summary>
        public bool Archived { get; set; }

        public List<NoteDto> Notes { get; set; } = new();
    }
}
