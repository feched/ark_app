using ClosedXML.Excel;

namespace ARK_Tests;

/// <summary>Генерирует тестовые книги Excel для проверки импорта учебного плана.</summary>
public static class CurriculumImportTestData
{
    public static byte[] CreateStandardWorkbook()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Учебный план");

        sheet.Cell(1, 1).Value = "УЧЕБНЫЙ ПЛАН";
        sheet.Cell(2, 1).Value = "Специальность 09.02.07";

        sheet.Cell(3, 1).Value = "Индекс";
        sheet.Cell(3, 2).Value = "Наименование дисциплин";
        sheet.Cell(3, 3).Value = "Всего часов";
        sheet.Cell(3, 4).Value = "1 семестр";
        sheet.Cell(3, 5).Value = "2 семестр";
        sheet.Cell(3, 6).Value = "3 семестр";

        sheet.Cell(4, 1).Value = "ОУД.01";
        sheet.Cell(4, 2).Value = "Русский язык";
        sheet.Cell(4, 3).Value = 100;
        sheet.Cell(4, 4).Value = 50;
        sheet.Cell(4, 5).Value = 50;

        sheet.Cell(5, 1).Value = "СГ.02";
        sheet.Cell(5, 2).Value = "История";
        sheet.Cell(5, 3).Value = 80;
        sheet.Cell(5, 4).Value = 40;
        sheet.Cell(5, 5).Value = 40;

        sheet.Cell(6, 1).Value = "ОП.03";
        sheet.Cell(6, 2).Value = "Базы данных";
        sheet.Cell(6, 3).Value = 120;
        sheet.Cell(6, 4).Value = 60;
        sheet.Cell(6, 5).Value = 60;

        // Строка с нераспознанным индексом — должна попасть в предпросмотр красной.
        sheet.Cell(7, 1).Value = "???";
        sheet.Cell(7, 2).Value = "Неизвестная дисциплина";
        sheet.Cell(7, 4).Value = 30;

        return Save(workbook);
    }

    public static byte[] CreateWorkbookWithDuplicateIndex()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("План");

        sheet.Cell(1, 1).Value = "Индекс";
        sheet.Cell(1, 2).Value = "Наименование";
        sheet.Cell(1, 3).Value = "1 сем.";
        sheet.Cell(1, 4).Value = "2 сем.";

        sheet.Cell(2, 1).Value = "ОУД.01";
        sheet.Cell(2, 2).Value = "Русский язык";
        sheet.Cell(2, 3).Value = 60;
        sheet.Cell(2, 4).Value = 40;

        sheet.Cell(3, 1).Value = "ОУД.01";
        sheet.Cell(3, 2).Value = "Литература";
        sheet.Cell(3, 3).Value = 30;
        sheet.Cell(3, 4).Value = 30;

        sheet.Cell(4, 1).Value = "СГ.02";
        sheet.Cell(4, 2).Value = "История";
        sheet.Cell(4, 3).Value = "80";
        sheet.Cell(4, 4).Value = "";

        return Save(workbook);
    }

    public static byte[] CreateWorkbookWithoutHeader()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Лист1");
        sheet.Cell(1, 1).Value = "Просто текст";
        sheet.Cell(2, 1).Value = "Без таблицы";
        return Save(workbook);
    }

    /// <summary>
    /// Книга со служебными строками, битым индексом и отдельными воспитательными
    /// дисциплинами («Классные часы», «Разговоры о важном»).
    /// </summary>
    public static byte[] CreateWorkbookWithServiceRows()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("План");

        sheet.Cell(1, 1).Value = "Индекс";
        sheet.Cell(1, 2).Value = "Наименование дисциплин";
        sheet.Cell(1, 3).Value = "1 семестр";
        sheet.Cell(1, 4).Value = "2 семестр";

        // Нумерация колонок — не дисциплина.
        sheet.Cell(2, 1).Value = "1";
        sheet.Cell(2, 2).Value = "2";
        sheet.Cell(2, 3).Value = 15;
        sheet.Cell(2, 4).Value = 16;

        // Строки циклов и разделов.
        sheet.Cell(3, 1).Value = "О.00";
        sheet.Cell(3, 2).Value = "Общеобразовательные учебные дисциплины";
        sheet.Cell(3, 3).Value = 612;
        sheet.Cell(4, 1).Value = "ОУД";
        sheet.Cell(4, 2).Value = "Общие дисциплины";
        sheet.Cell(4, 3).Value = 612;
        sheet.Cell(14, 1).Value = "СГ.00";
        sheet.Cell(14, 2).Value = "Социально-гуманитарный цикл";
        sheet.Cell(14, 3).Value = 96;
        sheet.Cell(11, 1).Value = "ПМ.00";
        sheet.Cell(11, 2).Value = "Профессиональные модули";
        sheet.Cell(11, 3).Value = 100;

        // Обычная дисциплина.
        sheet.Cell(5, 1).Value = "ОУД.01";
        sheet.Cell(5, 2).Value = "Русский язык";
        sheet.Cell(5, 3).Value = 34;
        sheet.Cell(5, 4).Value = 38;

        // Номера пунктов в индексе — не дисциплина.
        sheet.Cell(6, 1).Value = "7,10";
        sheet.Cell(6, 2).Value = "Служебная строка";
        sheet.Cell(6, 3).Value = 10;

        // Воспитательные дисциплины без индекса СПО.
        sheet.Cell(8, 2).Value = "Разговоры о важном";
        sheet.Cell(8, 3).Value = 17;
        sheet.Cell(8, 4).Value = 18;
        sheet.Cell(9, 1).Value = "КЧ.01";
        sheet.Cell(9, 2).Value = "Классные часы";
        sheet.Cell(9, 3).Value = 17;

        // Сломанный индекс — должен остаться в предпросмотре красным.
        sheet.Cell(10, 1).Value = "???";
        sheet.Cell(10, 2).Value = "Сломанная дисциплина";
        sheet.Cell(10, 3).Value = 10;

        // ПМ.01 — контейнер: его часы входят в МДК.01.01.
        sheet.Cell(12, 1).Value = "ПМ.01";
        sheet.Cell(12, 2).Value = "Модуль 1";
        sheet.Cell(12, 3).Value = 100;
        sheet.Cell(13, 1).Value = "МДК.01.01";
        sheet.Cell(13, 2).Value = "Дисциплина модуля";
        sheet.Cell(13, 3).Value = 60;

        sheet.Cell(15, 1).Value = "ПП.02.";
        sheet.Cell(15, 2).Value = "Производственная практика";
        sheet.Cell(15, 4).Value = 144;

        // Итоговая строка.
        sheet.Cell(16, 1).Value = "Всего";
        sheet.Cell(16, 3).Value = 999;

        return Save(workbook);
    }

    /// <summary>
    /// Книга со сдвинутым заголовком и объединёнными ячейками семестров:
    /// парсер должен найти колонки по тексту, а не по жёстким номерам.
    /// </summary>
    public static byte[] CreateWorkbookWithMergedShiftedHeader()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Сдвиг");

        sheet.Range(1, 1, 1, 10).Merge();
        sheet.Cell(1, 1).Value = "Учебный план";

        sheet.Cell(2, 2).Value = "Индекс";
        sheet.Cell(2, 3).Value = "Наименование дисциплин";
        sheet.Range(2, 7, 2, 8).Merge();
        sheet.Cell(2, 7).Value = "1 семестр";
        sheet.Range(2, 9, 2, 10).Merge();
        sheet.Cell(2, 9).Value = "2 семестр";

        sheet.Cell(3, 2).Value = "ОП.03";
        sheet.Cell(3, 3).Value = "Базы данных";
        sheet.Cell(3, 7).Value = 60;
        sheet.Cell(3, 9).Value = 60;

        sheet.Cell(4, 2).Value = "МДК.01.01";
        sheet.Cell(4, 3).Value = "Проектирование баз данных";
        sheet.Cell(4, 7).Value = 40;
        sheet.Cell(4, 9).Value = 20;

        return Save(workbook);
    }

    public static string RealPlanPath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "real-plan-09.02.11.xlsx");

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
