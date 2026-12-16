using System;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Сообщение преподавателя методисту. Хранится в таблице <c>note</c>:
    /// отправитель, получатель, текст и признак прочтения.
    /// </summary>
    public class Note
    {
        public int Id { get; set; }

        public int? SenderId { get; set; }
        public User? Sender { get; set; }

        public int? RecipientId { get; set; }
        public User? Recipient { get; set; }

        public string? Description { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>0 — не прочитано, 1 — прочитано.</summary>
        public int Status { get; set; }
    }
}
