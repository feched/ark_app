namespace ARK_Domain.Entities
{
    /// <summary>
    /// Количество часов дисциплины в конкретном семестре учебного плана.
    /// </summary>
    public class SemesterLoad
    {
        public int Id { get; set; }

        public int CurriculumItemId { get; set; }
        public CurriculumItem? CurriculumItem { get; set; }

        /// <summary>Номер семестра: 1–8.</summary>
        public int SemesterNumber { get; set; }

        public int Hours { get; set; }

        /// <summary>В семестре есть экзамен.</summary>
        public bool IsExam { get; set; }

        /// <summary>В семестре есть зачёт.</summary>
        public bool IsTest { get; set; }

        /// <summary>В семестре есть дифференцированный зачёт.</summary>
        public bool IsDiffTest { get; set; }
    }
}
