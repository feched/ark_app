using System;

namespace ARK_Domain.Entities
{
    /// <summary>
    /// Ассистент преподавателя на экзамене (M18): связывает особое событие
    /// экзамена с преподавателем-ассистентом.
    /// </summary>
    public class ScheduleSpecialAssistant
    {
        public int Id { get; set; }

        public int SpecialEntryId { get; set; }
        public ScheduleSpecialEntry? SpecialEntry { get; set; }

        public int TeacherId { get; set; }
        public User? Teacher { get; set; }
    }
}
