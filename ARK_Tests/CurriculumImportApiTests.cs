using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using API_ARK.DTOs;
using ARK_Infrastructure.Services;

namespace ARK_Tests;

public class CurriculumImportApiTests
{
    [Fact]
    public async Task ImportPreview_ReturnsRecognizedRowsAndWarnings()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var curriculumId = await CreateCurriculumAsync(client);

        using var form = CreateImportForm(CurriculumImportTestData.CreateStandardWorkbook());
        var response = await client.PostAsync(
            $"api/curricula/import?curriculumId={curriculumId}",
            form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var preview = await response.Content.ReadFromJsonAsync<CurriculumImportPreview>();

        Assert.NotNull(preview);
        Assert.Equal(curriculumId, preview!.CurriculumId);
        Assert.Equal(3, preview.RecognizedCount);
        Assert.Equal(1, preview.SkippedCount);
        Assert.Equal("ОУД.01", preview.Rows[0].Index);
        Assert.Equal(100, preview.Rows[0].TotalHours);
        Assert.Contains(preview.Warnings, warning => warning.Contains("Не распознано"));
    }

    [Fact]
    public async Task ConfirmImport_SavesItemsHoursAndCreatesMissingDisciplines()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var curriculumId = await CreateCurriculumAsync(client);
        var preview = await LoadPreviewAsync(client, curriculumId);

        var confirm = await ConfirmAsync(client, curriculumId, preview, replaceExisting: true);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var detail = await client.GetFromJsonAsync<CurriculumDetailDto>(
            $"api/curricula/{curriculumId}");

        Assert.NotNull(detail);
        Assert.Equal(3, detail!.Items.Count);
        Assert.Equal(300, detail.TotalHours);

        var russian = detail.Items.Single(item => item.Code == "ОУД.01");
        Assert.Equal("Русский язык", russian.DisciplineName);
        Assert.Equal(100, russian.TotalHours);
        Assert.Equal(50, russian.SemesterLoads.Single(load => load.SemesterNumber == 1).Hours);

        var disciplinesJson = await client.GetAsync("api/disciplines");
        Assert.Equal(HttpStatusCode.OK, disciplinesJson.StatusCode);
        var disciplines = await disciplinesJson.Content.ReadFromJsonAsync<List<JsonElement>>();
        var names = disciplines!.Select(item => item.GetProperty("nameDiscipline").GetString()).ToList();
        Assert.Contains("Русский язык", names);
        Assert.Contains("История", names);
        Assert.Contains("Базы данных", names);
    }

    [Fact]
    public async Task ConfirmImport_WithoutReplacement_WhenPlanHasItems_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var curriculumId = await CreateCurriculumAsync(client);
        var preview = await LoadPreviewAsync(client, curriculumId);

        var first = await ConfirmAsync(client, curriculumId, preview, replaceExisting: true);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await ConfirmAsync(client, curriculumId, preview, replaceExisting: false);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);

        var json = await ApiTestHelpers.ReadJsonAsync(second);
        Assert.Contains("замен", json.GetProperty("message").GetString()!,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Import_AsTeacher_ReturnsForbidden()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "teacher");
        client.WithBearer(auth.AccessToken);

        using var form = CreateImportForm(CurriculumImportTestData.CreateStandardWorkbook());
        var response = await client.PostAsync("api/curricula/import?curriculumId=1", form);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ImportRealPlan_Confirm_SavesAllDisciplinesWithoutDoubleCountingModules()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var curriculumId = await CreateCurriculumAsync(client);
        var bytes = await File.ReadAllBytesAsync(CurriculumImportTestData.RealPlanPath);

        using var form = CreateImportForm(bytes);
        var previewResponse = await client.PostAsync(
            $"api/curricula/import?curriculumId={curriculumId}",
            form);
        previewResponse.EnsureSuccessStatusCode();

        var preview = await previewResponse.Content.ReadFromJsonAsync<CurriculumImportPreview>();
        Assert.NotNull(preview);
        Assert.Equal(52, preview!.RecognizedCount);
        Assert.True(preview.IgnoredCount > 0);
        Assert.DoesNotContain(preview.Rows, row => row.Index.StartsWith("ПМ.", StringComparison.Ordinal));

        var confirm = await ConfirmAsync(client, curriculumId, preview, replaceExisting: true);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var detail = await client.GetFromJsonAsync<CurriculumDetailDto>(
            $"api/curricula/{curriculumId}");
        Assert.NotNull(detail);
        Assert.Equal(52, detail!.Items.Count);
        Assert.Equal(5940, detail.TotalHours);

        var russian = detail.Items.Single(item => item.Code == "ОУД.01");
        Assert.Equal(78, russian.TotalLoad);
        Assert.Equal(78, russian.TotalHours);
        Assert.Equal(72, russian.SemesterTotal);
        Assert.Equal(6, russian.Attestation);
        Assert.True(russian.SemesterLoads.Single(load => load.SemesterNumber == 2).IsExam);
    }

    private static async Task<int> CreateCurriculumAsync(HttpClient client)
    {
        var lookups = await ApiTestHelpers.GetLookupIdsAsync(client);
        var response = await client.PostAsJsonAsync("api/curricula", new CurriculumRequest
        {
            SpecializationId = lookups.SpecializationId,
            Year = 2026,
            Name = "Импорт из Excel"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<CurriculumDetailDto>();
        return created!.Id;
    }

    private static async Task<CurriculumImportPreview> LoadPreviewAsync(
        HttpClient client,
        int curriculumId)
    {
        using var form = CreateImportForm(CurriculumImportTestData.CreateStandardWorkbook());
        var response = await client.PostAsync(
            $"api/curricula/import?curriculumId={curriculumId}",
            form);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CurriculumImportPreview>())!;
    }

    private static Task<HttpResponseMessage> ConfirmAsync(
        HttpClient client,
        int curriculumId,
        CurriculumImportPreview preview,
        bool replaceExisting)
    {
        var items = preview.Rows
            .Where(row => row.IsRecognized)
            .Select(row => new
            {
                RowNumber = row.RowNumber,
                Code = row.Index,
                Name = row.Name,
                TotalLoad = row.TotalLoad,
                IndependentWork = row.IndependentWork,
                TotalClasses = row.TotalClasses,
                Theory = row.Theory,
                Labs = row.Labs,
                Coursework = row.Coursework,
                Practice = row.Practice,
                Consultations = row.Consultations,
                Attestation = row.Attestation,
                SemesterLoads = row.SemesterHours.Select(load => new
                {
                    load.SemesterNumber,
                    load.Hours,
                    load.IsExam,
                    load.IsTest,
                    load.IsDiffTest
                })
            });

        return client.PostAsJsonAsync("api/curricula/import/confirm", new
        {
            CurriculumId = curriculumId,
            ReplaceExisting = replaceExisting,
            TotalLoad = preview.TotalHours > 0 ? preview.TotalHours : (int?)null,
            Items = items
        });
    }

    private static MultipartFormDataContent CreateImportForm(byte[] bytes)
    {
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");

        return new MultipartFormDataContent
        {
            { fileContent, "file", "plan.xlsx" }
        };
    }
}
