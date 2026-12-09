using System;

namespace ARK_Domain.Services
{
    /// <summary>
    /// Учебный год начинается 1 сентября. Группа относится к тому учебному
    /// году, для которого она создана (поле year_admission хранит 1 сентября).
    /// </summary>
    public static class AcademicYear
    {
        public const int StartMonth = 9;

        public static int StartYear(DateTime date) =>
            date.Month >= StartMonth ? date.Year : date.Year - 1;

        public static int StartYear(DateOnly date) =>
            date.Month >= StartMonth ? date.Year : date.Year - 1;

        public static DateTime Start(DateTime date) =>
            new(StartYear(date), StartMonth, 1, 0, 0, 0, DateTimeKind.Utc);

        public static string Label(int startYear) =>
            $"{startYear}/{(startYear + 1) % 100:00}";
    }
}
