using System;
using System.Collections.Generic;
using System.Text;

namespace ARK_Domain.Entities
{
    public class Role
    {
        public int Id { get; set; }
        public string NameRole { get; set; } = string.Empty;

        /// <summary>Псевдоним роли для отображения пользователю (на русском языке).</summary>
        public string? Alias { get; set; }

        public string? Description { get; set; }
        public ICollection<User> Users { get; set; } = new List<User>();
    }
}
