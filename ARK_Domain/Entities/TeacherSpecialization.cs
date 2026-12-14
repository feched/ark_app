namespace ARK_Domain.Entities
{
    /// <summary>
    /// Специальность, за которой закреплён преподаватель. Если у преподавателя
    /// есть хотя бы одно закрепление, он может вести занятия только у групп
    /// этих специальностей. Без закреплений ограничение не действует.
    /// </summary>
    public class TeacherSpecialization
    {
        public int Id { get; set; }

        public int TeacherId { get; set; }
        public User? Teacher { get; set; }

        public int SpecializationId { get; set; }
        public Specialization? Specialization { get; set; }
    }
}
