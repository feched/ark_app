using System;
using System.Collections.Generic;
using System.Text;

namespace ARK_Domain.Entities
{
    public class Cabinet
    {
        public int Id { get; set; }
        public int? CorpusId { get; set; }
        public Corpus? Corpus { get; set; }

        public int? TypeCabinetId { get; set; }
        public TypeCabinet? TypeCabinet { get; set; }

        public string NumCab { get; set; } = string.Empty;
    }
}
