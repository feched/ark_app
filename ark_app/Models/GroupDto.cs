using System;

namespace ark_app.Models
{
    public class GroupDto
    {
        public int Id { get; set; }
        public string NumberGroup { get; set; } = string.Empty;
        public string ShortName { get; set; } = string.Empty;
        public int CorpusId { get; set; }
        public string CorpusName { get; set; } = string.Empty;
        public int CourseId { get; set; }
        public string CourseName { get; set; } = string.Empty;
        public int SpecializationId { get; set; }
        public string SpecializationName { get; set; } = string.Empty;
        public DateTime YearAdmission { get; set; }

        /// <summary>Короткое обозначение для общего расписания: «102».</summary>
        public string ShortDisplayName => NumberGroup;

        /// <summary>Полное обозначение для методиста: «102 РУПО-26».</summary>
        public string DisplayName
        {
            get
            {
                if (YearAdmission == default)
                    return NumberGroup;

                var year = (YearAdmission.Year % 100).ToString("00");
                return string.IsNullOrWhiteSpace(ShortName)
                    ? $"{NumberGroup}-{year}"
                    : $"{NumberGroup} {ShortName}-{year}";
            }
        }
    }
}
