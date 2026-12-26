using System;
using System.Globalization;
using System.Net.Http;
using System.Threading.Tasks;
using ark_app.Models;

namespace ark_app.Services;

public sealed partial class ApiClient
{
    public async Task<SchedulePdfResult> DownloadSchedulePdfAsync(
        int corpusId,
        DateTime date,
        int? groupId = null,
        int? semester = null)
    {
        var url = $"api/schedule/pdf?corpusId={corpusId}" +
                  $"&date={date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        if (groupId.HasValue && groupId.Value > 0)
            url += $"&groupId={groupId.Value}";
        if (semester.HasValue)
            url += $"&semester={semester.Value}";

        try
        {
            using var response = await _http.GetAsync(url);
            if (!response.IsSuccessStatusCode)
                return SchedulePdfResult.Fail(await ReadErrorAsync(response));

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (!string.Equals(mediaType, "application/pdf", StringComparison.OrdinalIgnoreCase))
                return SchedulePdfResult.Fail("Сервер вернул файл не в формате PDF.");

            var bytes = await response.Content.ReadAsByteArrayAsync();
            if (!IsPdf(bytes))
                return SchedulePdfResult.Fail("Полученный файл PDF повреждён.");

            return SchedulePdfResult.Ok(bytes);
        }
        catch (Exception ex)
        {
            return SchedulePdfResult.Fail($"Не удалось скачать PDF: {ex.Message}");
        }
    }

    private static bool IsPdf(byte[]? bytes) =>
        bytes is { Length: >= 4 } &&
        bytes[0] == 0x25 && // %
        bytes[1] == 0x50 && // P
        bytes[2] == 0x44 && // D
        bytes[3] == 0x46;   // F
}
