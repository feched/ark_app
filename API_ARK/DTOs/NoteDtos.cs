using System;

namespace API_ARK.DTOs
{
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
    }

    /// <summary>Запрос преподавателя на отправку сообщения методисту.</summary>
    public class CreateNoteRequest
    {
        public int RecipientId { get; set; }
        public string Text { get; set; } = string.Empty;
    }

    /// <summary>Получатель сообщения — методист.</summary>
    public class NoteRecipientDto
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
    }

    public class NoteInboxDto
    {
        public int UnreadCount { get; set; }
        public List<NoteDto> Notes { get; set; } = new();
    }
}
