using System.Net.Http.Json;
using ARK_Domain.Entities;
using ARK_Domain.Services;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

/// <summary>
/// Поиск дисциплин по индексу и названию. Запрос нормализуется: точки,
/// дефисы и пробелы не важны, регистр игнорируется.
/// </summary>
public class DisciplinesSearchApiTests
{
    [Theory]
    [InlineData("мдк 02 02")]
    [InlineData("МДК.02.02")]
    [InlineData("мдк0202")]
    [InlineData("02.02")]
    public async Task GetAll_ByIndex_FindsDisciplineRegardlessOfSeparators(string query)
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var disciplineId = await SeedDisciplineAsync(
            factory,
            name: "Разработка программных модулей",
            code: "МДК.02.02");

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var rows = await client.GetFromJsonAsync<List<DisciplineRow>>(
            $"api/disciplines?search={Uri.EscapeDataString(query)}");

        Assert.NotNull(rows);
        var match = Assert.Single(rows!);
        Assert.Equal(disciplineId, match.Id);
        Assert.Equal("МДК.02.02", match.Code);
        Assert.Equal("Разработка программных модулей", match.NameDiscipline);
    }

    [Fact]
    public async Task GetAll_ByPartialName_FindsDiscipline()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var disciplineId = await SeedDisciplineAsync(
            factory,
            name: "Разработка программных модулей",
            code: "МДК.02.02");
        await SeedDisciplineAsync(factory, name: "Математика", code: "ЕН.01");

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var rows = await client.GetFromJsonAsync<List<DisciplineRow>>(
            "api/disciplines?search=программных");

        Assert.NotNull(rows);
        var match = Assert.Single(rows!);
        Assert.Equal(disciplineId, match.Id);
    }

    [Fact]
    public async Task GetAll_WithoutSearch_ReturnsEveryDiscipline()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        await SeedDisciplineAsync(factory, name: "Математика", code: "ЕН.01");
        await SeedDisciplineAsync(factory, name: "Разработка программных модулей", code: "МДК.02.02");

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var rows = await client.GetFromJsonAsync<List<DisciplineRow>>("api/disciplines");

        Assert.NotNull(rows);
        Assert.Equal(3, rows!.Count); // Математика приходит из базового сида.
    }

    [Fact]
    public void Normalizer_RemovesSeparatorsAndLowercases()
    {
        Assert.Equal("мдк0202", SearchNormalizer.Normalize("МДК.02.02"));
        Assert.Equal("мдк0202", SearchNormalizer.Normalize("мдк 02 02"));
        Assert.Equal("мдк0202", SearchNormalizer.Normalize(" мдк-02-02 "));
    }

    private static async Task<int> SeedDisciplineAsync(
        ApiFactory factory,
        string name,
        string code)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var discipline = new Discipline { NameDiscipline = name };
        db.Disciplines.Add(discipline);

        var specialization = await db.Specializations.FirstAsync();
        var curriculum = new Curriculum
        {
            SpecializationId = specialization.Id,
            Year = 2030,
            Name = $"План {code}"
        };
        db.Curricula.Add(curriculum);
        await db.SaveChangesAsync();

        db.CurriculumItems.Add(new CurriculumItem
        {
            CurriculumId = curriculum.Id,
            DisciplineId = discipline.Id,
            Index = 1,
            Code = code
        });
        await db.SaveChangesAsync();

        return discipline.Id;
    }

    private sealed class DisciplineRow
    {
        public int Id { get; set; }
        public string NameDiscipline { get; set; } = string.Empty;
        public string? Code { get; set; }
        public int CurriculumCount { get; set; }
    }
}
