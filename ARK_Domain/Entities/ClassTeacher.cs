namespace ARK_Domain.Entities
{
    /// <summary>
    /// Классный руководитель группы (M17). Закрепление преподавателя за
    /// группой в роли классного руководителя. У группы может быть только
    /// один классный руководитель; он ведёт у неё «Разговоры о важном».
    /// </summary>
    public class ClassTeacher
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group? Group { get; set; }

        public int TeacherId { get; set; }
        public User? Teacher { get; set; }
    }
}
