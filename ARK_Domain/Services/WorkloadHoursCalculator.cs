using System;
using System.Linq;
using ARK_Domain.Entities;

namespace ARK_Domain.Services
{
    /// <summary>
    /// Расчёт нагрузки преподавателя по строке учебного плана.
    /// Если дисциплина делится на подгруппы, лабораторные и практические
    /// занятия проводятся для каждой подгруппы, поэтому их часы удваиваются.
    /// Остальные виды нагрузки (теория, практики, консультации и т. п.)
    /// остаются без изменений.
    /// </summary>
    public static class WorkloadHoursCalculator
    {
        /// <summary>Лабораторные и практические занятия (колонка J плана).</summary>
        public static int GetPracticalHours(CurriculumItem item) =>
            Math.Max(0, item.Labs);

        /// <summary>Базовая нагрузка строки плана без удвоения подгрупп.</summary>
        public static int GetBaseHours(CurriculumItem item)
        {
            if (item.TotalLoad > 0)
                return item.TotalLoad;

            var semesterHours = item.SemesterLoads?.Sum(load => load.Hours) ?? 0;
            if (semesterHours > 0)
                return semesterHours;

            return Math.Max(0, item.Theory) +
                   GetPracticalHours(item) +
                   Math.Max(0, item.Practice) +
                   Math.Max(0, item.Coursework) +
                   Math.Max(0, item.Consultations) +
                   Math.Max(0, item.Attestation);
        }

        /// <summary>
        /// Итоговая нагрузка преподавателя: при признаке подгрупп к базовым
        /// часам добавляется вторая копия лабораторных/практических часов.
        /// </summary>
        public static int GetTotalHours(CurriculumItem item)
        {
            if (item is null)
                return 0;

            var baseHours = GetBaseHours(item);
            if (!item.IsSubgrouped)
                return baseHours;

            return baseHours + GetPracticalHours(item);
        }
    }
}
