using System.IO.Compression;
using System.Net;
using System.Text;
using API_ARK.DTOs;
using API_ARK.Services;

namespace ARK_Tests;

public class SchedulePdfTests
{
    private const string Wednesday = "2026-12-02";

    [Fact]
    public async Task CorpusSchedulePdf_IsAvailableAnonymously_AndReturnsValidPdf()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = ApiTestHelpers.CreateClient(factory);
        var response = await client.GetAsync(
            $"api/schedule/pdf?corpusId={seed.CorpusId}&date={Wednesday}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        AssertValidPdf(bytes);
        Assert.True(bytes.Length > 1000, $"PDF слишком мал: {bytes.Length} байт");

        // В PDF должна быть встроена кириллическая гарнитура с Unicode-картой
        // и присутствовать текст (операторы вывода текста в сжатых потоках).
        var raw = Encoding.ASCII.GetString(bytes);
        Assert.Contains("%PDF", raw);
        Assert.Contains("/Type /Page", raw);

        var decoded = ExtractDecodedStreams(bytes);
        Assert.Contains("beginbfchar", decoded) ;
        Assert.True(
            decoded.Contains("Tj") || decoded.Contains("TJ"),
            "В PDF не найдено ни одного оператора вывода текста.");
        // «Р» (U+0420) и «П» (U+041F) из заголовка «Расписание» должны быть
        // в Unicode-карте встроенного шрифта.
        Assert.True(
            decoded.Contains("0420", StringComparison.OrdinalIgnoreCase) &&
            decoded.Contains("041F", StringComparison.OrdinalIgnoreCase),
            "В Unicode-карте шрифта не найдены кириллические символы.");
    }

    [Fact]
    public async Task CorpusSchedulePdf_WithGroupId_ReturnsPdfForSelectedGroup()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = ApiTestHelpers.CreateClient(factory);
        var response = await client.GetAsync(
            $"api/schedule/pdf?corpusId={seed.CorpusId}&date={Wednesday}&groupId={seed.Group1Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        AssertValidPdf(await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task CorpusSchedulePdf_WithUnknownCorpus_ReturnsNotFound()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.GetAsync($"api/schedule/pdf?corpusId=99999&date={Wednesday}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CorpusSchedulePdf_WithUnknownGroup_ReturnsNotFound()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.GetAsync(
            $"api/schedule/pdf?corpusId={seed.CorpusId}&date={Wednesday}&groupId=99999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CorpusSchedulePdf_ForEmptyDay_StillReturnsPdf()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var response = await client.GetAsync(
            $"api/schedule/pdf?corpusId={seed.CorpusId}&date={Wednesday}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        AssertValidPdf(bytes);
    }

    [Fact]
    public void Builder_RendersCyrillicSchedule_WithReplacementAndAssistants()
    {
        var schedule = new CorpusScheduleDto
        {
            CorpusId = 1,
            CorpusName = "Главный корпус",
            Date = "2026-12-02",
            DayOfWeek = 3,
            Lessons = new List<ScheduleLessonDto>
            {
                new() { Id = 1, Number = 1, TimeStart = "09:00", TimeEnd = "09:45" },
                new() { Id = 2, Number = 2, TimeStart = "09:50", TimeEnd = "10:35" }
            },
            Groups = new List<CorpusScheduleGroupDto>
            {
                new()
                {
                    GroupId = 1,
                    NumberGroup = "101",
                    CourseName = "1 курс",
                    Entries = new List<ScheduleEntryDto>
                    {
                        new()
                        {
                            Id = 1, LessonNumber = 1, Discipline = "Математика",
                            Teacher = "Иванова Е. А.", Cabinet = "101",
                            IsReplacement = true, ReplacementTeacher = "Петров А. В.",
                            SubgroupNumber = "1"
                        },
                        new()
                        {
                            Id = 2, LessonNumber = 2, Discipline = "Экзамен по информатике",
                            Teacher = "Сидорова О. И.", Cabinet = "202",
                            IsSpecial = true, SpecialKind = "Exam", Letter = "Э",
                            SpecialLabel = "Экзамен по информатике",
                            Assistants = new List<string> { "Петров А. В." }
                        }
                    }
                }
            }
        };

        var bytes = SchedulePdfBuilder.Build(schedule, new DateOnly(2026, 12, 2), "101");

        AssertValidPdf(bytes);
        var decoded = ExtractDecodedStreams(bytes);
        Assert.True(decoded.Contains("Tj") || decoded.Contains("TJ"));
    }

    private static void AssertValidPdf(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 100, "PDF пуст или слишком мал.");

        var header = Encoding.ASCII.GetString(bytes, 0, 5);
        Assert.StartsWith("%PDF-", header);

        var raw = Encoding.ASCII.GetString(bytes);
        Assert.Contains("/Type /Page", raw);
        Assert.Contains("%%EOF", raw);
    }

    /// <summary>
    /// Распаковывает FlateDecode-потоки PDF и склеивает их в одну строку,
    /// чтобы проверить наличие текстовых операторов и Unicode-карты шрифта.
    /// </summary>
    private static string ExtractDecodedStreams(byte[] bytes)
    {
        var raw = Encoding.Latin1.GetString(bytes);
        var builder = new StringBuilder();
        var position = 0;

        while (true)
        {
            var streamIndex = raw.IndexOf("stream", position, StringComparison.Ordinal);
            if (streamIndex < 0)
                break;

            // Пропускаем служебные слова stream/endstream.
            var dataStart = streamIndex + "stream".Length;
            if (dataStart < raw.Length && raw[dataStart] == '\r')
                dataStart++;
            if (dataStart < raw.Length && raw[dataStart] == '\n')
                dataStart++;

            var endIndex = raw.IndexOf("endstream", dataStart, StringComparison.Ordinal);
            if (endIndex < 0)
                break;

            position = endIndex + "endstream".Length;

            var dictionaryStart = raw.LastIndexOf("<<", streamIndex, StringComparison.Ordinal);
            var dictionary = dictionaryStart >= 0
                ? raw.Substring(dictionaryStart, streamIndex - dictionaryStart)
                : string.Empty;

            var length = endIndex - dataStart;
            if (length <= 0)
                continue;

            var data = new byte[length];
            Array.Copy(bytes, dataStart, data, 0, length);

            if (dictionary.Contains("FlateDecode", StringComparison.Ordinal))
            {
                try
                {
                    using var compressed = new MemoryStream(data);
                    using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
                    using var reader = new StreamReader(zlib, Encoding.Latin1);
                    builder.AppendLine(reader.ReadToEnd());
                    continue;
                }
                catch (InvalidDataException)
                {
                    // Некоторые потоки могут быть не сжаты или обрезаны — пробуем как есть.
                }
            }

            builder.AppendLine(Encoding.Latin1.GetString(data));
        }

        return builder.ToString();
    }
}
