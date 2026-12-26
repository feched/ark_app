using System;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Сообщение преподавателя методисту (уведомление). Хранится в таблице <c>note</c>:
    /// отправитель, получатель, текст, статус обработки (0 — не прочитано,
    /// 1 — прочитано, 2 — выполнено) и необязательный контекст отмены занятия.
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

        /// <summary>0 — не прочитано, 1 — прочитано, 2 — выполнено (архив).</summary>
        public int Status { get; set; }

        /// <summary>Когда уведомление отмечено выполненным (статус 2).</summary>
        public DateTime? CompletedAt { get; set; }

        /// <summary>Кто отметил уведомление выполненным (методист или админ).</summary>
        public int? CompletedBy { get; set; }

        /// <summary>Тип уведомления: message — обычное сообщение, cancel_lesson — отмена занятия.</summary>
        public string? Kind { get; set; }

        /// <summary>Дата занятия, к которому относится уведомление (для отмены пары).</summary>
        public DateOnly? LessonDate { get; set; }

        /// <summary>Номер пары (например, «1»), к которой относится уведомление.</summary>
        public string? LessonNumber { get; set; }

        /// <summary>Название группы, к которой относится уведомление.</summary>
        public string? GroupName { get; set; }
    }
}
