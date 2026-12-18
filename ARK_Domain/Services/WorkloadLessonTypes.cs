using System;

namespace ARK_Domain.Services
{
    /// <summary>
    /// Виды занятий в нагрузке преподавателя (M14). Коды используются в API,
    /// числовые идентификаторы — в справочнике type_lessons исходной БД.
    /// </summary>
    public static class WorkloadLessonTypes
    {
        public const int TheoryId = 1;
        public const int PracticeId = 2;

        public const string Theory = "Theory";
        public const string Practice = "Practice";

        public const string TheoryName = "Теория";
        public const string PracticeName = "Практика";

        /// <summary>
        /// Приводит код или русское название вида занятия к каноническому коду.
        /// Пустая строка означает «вид не задан» (старый формат нагрузки).
        /// </summary>
        public static string? Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var trimmed = value.Trim();
            if (string.Equals(trimmed, Theory, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, TheoryName, StringComparison.OrdinalIgnoreCase))
            {
                return Theory;
            }

            if (string.Equals(trimmed, Practice, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, PracticeName, StringComparison.OrdinalIgnoreCase))
            {
                return Practice;
            }

            return null;
        }

        public static int? IdFor(string? lessonType) =>
            Normalize(lessonType) switch
            {
                Theory => TheoryId,
                Practice => PracticeId,
                _ => null
            };

        public static string? CodeForId(int? typeLessonsId) =>
            typeLessonsId switch
            {
                TheoryId => Theory,
                PracticeId => Practice,
                _ => null
            };

        public static string NameForId(int? typeLessonsId) =>
            typeLessonsId switch
            {
                TheoryId => TheoryName,
                PracticeId => PracticeName,
                _ => string.Empty
            };

        public static string NameFor(string? lessonType) =>
            Normalize(lessonType) switch
            {
                Theory => TheoryName,
                Practice => PracticeName,
                _ => string.Empty
            };

        public static bool IsTypedId(int? typeLessonsId) =>
            typeLessonsId is TheoryId or PracticeId;
    }
}
