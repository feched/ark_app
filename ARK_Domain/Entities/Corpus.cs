using System;
using System.Collections.Generic;
using System.Text;

namespace ARK_Domain.Entities
{
    public class Corpus
    {
        public int Id { get; set; }
        public string NameCorpus { get; set; } = string.Empty;
        public string? Description { get; set; }
    }
}
