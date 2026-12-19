using System;

namespace ARK_Domain.Services
{
    /// <summary>
    /// Правила особых событий расписания (M16): практика УП/ПП/ППД
    /// раскладывается по урокам буквами слова «ПРАКТИКА» (8 уроков),
    /// экзамен — буквами слова «ЭКЗАМЕН» (7 уроков) с аудиторией.
    /// </summary>
    public static class ScheduleSpecialRules
    {
        public const string PracticeKind = "Practice";
        public const string ExamKind = "Exam";

        public const string UpType = "UP";
        public const string PpType = "PP";
        public const string PpdType = "PPD";

        public const string PracticeWord = "ПРАКТИКА";
        public const string ExamWord = "ЭКЗАМЕН";

        public const int PracticeLessonCount = 8;
        public const int ExamLessonCount = 7;

        public static string? NormalizeKind(string? value)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return null;

            if (string.Equals(trimmed, PracticeKind, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "Практика", StringComparison.OrdinalIgnoreCase))
                return PracticeKind;

            if (string.Equals(trimmed, ExamKind, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "Экзамен", StringComparison.OrdinalIgnoreCase))
                return ExamKind;

            return null;
        }

        public static string? NormalizePracticeType(string? value)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return null;

            if (string.Equals(trimmed, UpType, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "УП", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "Учебная практика", StringComparison.OrdinalIgnoreCase))
                return UpType;

            if (string.Equals(trimmed, PpType, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "ПП", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "Производственная практика", StringComparison.OrdinalIgnoreCase))
                return PpType;

            if (string.Equals(trimmed, PpdType, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "ППД", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "Преддипломная практика", StringComparison.OrdinalIgnoreCase))
                return PpdType;

            return null;
        }

        public static string KindLabel(string? kind) =>
            NormalizeKind(kind) switch
            {
                PracticeKind => "Практика",
                ExamKind => "Экзамен",
                _ => string.Empty
            };

        public static string PracticeTypeName(string? practiceType) =>
            NormalizePracticeType(practiceType) switch
            {
                UpType => "УП",
                PpType => "ПП",
                PpdType => "ППД",
                _ => string.Empty
            };

        public static string PracticeTypeFullName(string? practiceType) =>
            NormalizePracticeType(practiceType) switch
            {
                UpType => "учебная практика",
                PpType => "производственная практика",
                PpdType => "преддипломная практика",
                _ => string.Empty
            };

        public static string WordFor(string? kind) =>
            NormalizeKind(kind) switch
            {
                PracticeKind => PracticeWord,
                ExamKind => ExamWord,
                _ => string.Empty
            };

        public static int LessonCountFor(string? kind) => WordFor(kind).Length;

        /// <summary>Буква события для урока с номером 1..N; иначе пустая строка.</summary>
        public static string LetterFor(string? kind, int lessonNumber)
        {
            var word = WordFor(kind);
            return lessonNumber >= 1 && lessonNumber <= word.Length
                ? word[lessonNumber - 1].ToString()
                : string.Empty;
        }

        public static string SpecialLabel(string? kind, string? practiceType)
        {
            var normalized = NormalizeKind(kind);
            if (normalized == PracticeKind)
            {
                var typeName = PracticeTypeName(practiceType);
                return string.IsNullOrEmpty(typeName) ? "Практика" : $"Практика · {typeName}";
            }

            return normalized == ExamKind ? "Экзамен" : string.Empty;
        }
    }
}
