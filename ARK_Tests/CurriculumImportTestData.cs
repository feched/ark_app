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

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
