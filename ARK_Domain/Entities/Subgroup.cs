namespace ARK_Domain.Entities
{
    /// <summary>
    /// Подгруппа внутри учебной группы. Используется для деления группы
    /// на иностранные языки, физическую культуру и другие потоки.
    /// </summary>
    public class Subgroup
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group? Group { get; set; }

        public string NumberSubgroup { get; set; } = string.Empty;
    }
}
