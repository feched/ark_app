namespace ARK_Domain.Services
{
    /// <summary>
    /// Расчёт часов учебного плана и остатка по дисциплине.
    ///
    /// Один урок в недельной сетке считается за один академический час
    /// (M18: переход на модель «1 урок = 1 час»). Коэффициент вынесен
    /// в константу, чтобы его можно было изменить централизованно.
    /// </summary>
    public static class CurriculumValidationService
    {
        /// <summary>Академических часов в одном уроке расписания.</summary>
        public const int AcademicHoursPerLesson = 1;

        /// <summary>Переводит количество уроков в академические часы.</summary>
        public static int CalculateScheduledHours(int lessonCount)
        {
            if (lessonCount <= 0)
                return 0;

            return lessonCount * AcademicHoursPerLesson;
        }

        /// <summary>
        /// Остаток часов по плану. Может быть отрицательным, если расписание
        /// уже вышло за лимит — это позволяет показать перерасход.
        /// </summary>
        public static int CalculateRemainingHours(int plannedHours, int lessonCount) =>
            plannedHours - CalculateScheduledHours(lessonCount);

        /// <summary>Остаток в уроках (округление вниз).</summary>
        public static int CalculateRemainingLessons(int plannedHours, int lessonCount) =>
            CalculateRemainingHours(plannedHours, lessonCount) / AcademicHoursPerLesson;

        /// <summary>
        /// Проверяет, поместится ли ещё один урок в лимит плана.
        /// Вызывать только при наличии учебного плана: plannedHours = 0
        /// означает, что часы на семестр не выделены.
        /// </summary>
        public static bool ExceedsLimit(int plannedHours, int lessonCount, int additionalLessons = 1) =>
            CalculateScheduledHours(lessonCount + additionalLessons) > plannedHours;
    }
}
