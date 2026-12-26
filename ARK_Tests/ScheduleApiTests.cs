using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

public class ScheduleApiTests
{
    private const string Wednesday = "2026-12-02";

    [Fact]
    public async Task GroupSchedule_IsAvailableAnonymously_AndReturnsWeekGrid()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = ApiTestHelpers.CreateClient(factory);
        var response = await client.GetAsync($"api/schedule/group/{seed.Group1Id}?date={Wednesday}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<GroupScheduleDto>();
        Assert.NotNull(body);
        Assert.Equal("101", body!.GroupNumber);
        Assert.Equal(6, body.Days.Count);
        Assert.Equal(2, body.Lessons.Count);

        var day = body.Days.Single(d => d.DayOfWeek == 3);
        var entry = Assert.Single(day.Entries);
        Assert.Equal("Математика", entry.Discipline);
        Assert.Equal("09:00", entry.TimeStart);
        Assert.Equal("09:45", entry.TimeEnd);
        Assert.Equal("101", entry.Cabinet);
        Assert.Equal("Иванова Е. А.", entry.Teacher);
    }

    [Fact]
    public async Task CorpusSchedule_ReturnsGroupsAndEntriesForDate()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = ApiTestHelpers.CreateClient(factory);
        var response = await client.GetAsync($"api/schedule/corpus/{seed.CorpusId}?date={Wednesday}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<CorpusScheduleDto>();
        Assert.NotNull(body);
        Assert.Equal(3, body!.DayOfWeek);
        Assert.Equal(2, body.Groups.Count);
        Assert.Equal(2, body.Lessons.Count);

        var group = body.Groups.Single(g => g.GroupId == seed.Group1Id);
        var entry = Assert.Single(group.Entries);
        Assert.Equal("Математика", entry.Discipline);
    }

    [Fact]
    public async Task TeacherSchedule_ReturnsLessonsOfTeacher()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 4, seed.Lesson2Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline2Id);

        using var client = await MethodistClientAsync(factory);
        var response = await client.GetAsync(
            $"api/schedule/teacher/{seed.Teacher1Id}?date=2026-12-03");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<TeacherScheduleDto>();
        Assert.NotNull(body);
        var day = body!.Days.Single(d => d.DayOfWeek == 4);
        Assert.Single(day.Entries);
        Assert.Equal("Информатика", day.Entries[0].Discipline);
    }

    [Fact]
    public async Task LessonsLookup_ReturnsNumericNumbersForClientGrid()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var lessons = await client.GetFromJsonAsync<List<ScheduleLessonDto>>(
            $"api/lookups/lessons?corpusId={seed.CorpusId}");

        Assert.NotNull(lessons);
        Assert.Equal(2, lessons!.Count);
        Assert.Equal(new[] { 1, 2 }, lessons.Select(l => l.Number).OrderBy(n => n));
        Assert.Equal("09:00", lessons[0].TimeStart);
    }

    [Fact]
    public async Task CreateEntry_AsMethodologist_ReturnsCreated()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "methodist");
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/schedule", Request(seed, day: 3, group: seed.Group1Id));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task CreateEntry_AsStudent_IsForbidden()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "student");
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/schedule", Request(seed, day: 3, group: seed.Group1Id));

        ApiTestHelpers.AssertForbidden(response);
    }

    [Fact]
    public async Task CreateEntry_WithTeacherConflict_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group2Id);
        request.TeacherId = seed.Teacher1Id;
        request.CabinetId = seed.Cabinet2Id;

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "teacher");
    }

    [Fact]
    public async Task CreateEntry_WithCabinetConflict_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group2Id);
        request.TeacherId = seed.Teacher2Id;
        request.CabinetId = seed.Cabinet1Id;

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "cabinet");
    }

    [Fact]
    public async Task CreateEntry_WithGroupConflict_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.TeacherId = seed.Teacher2Id;
        request.CabinetId = seed.Cabinet2Id;

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "group");
    }

    [Fact]
    public async Task CreateEntry_WithTeacherConflictInAnotherSemester_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id, semesterNumber: 1);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group2Id);
        request.TeacherId = seed.Teacher1Id;
        request.CabinetId = seed.Cabinet2Id;
        request.SemesterNumber = 2;

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "teacher");
    }

    [Fact]
    public async Task CreateEntry_WithLessonFromAnotherCorpus_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.LessonId = seed.OtherLessonId;

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdateEntry_CanMoveCabinet_AndKeepsItselfOutOfConflictCheck()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var entryId = await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.CabinetId = seed.Cabinet2Id;

        var response = await client.PutAsJsonAsync($"api/schedule/{entryId}", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var sameSlot = await client.PutAsJsonAsync($"api/schedule/{entryId}", request);
        Assert.Equal(HttpStatusCode.OK, sameSlot.StatusCode);

        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        var entry = schedule!.Days.Single(d => d.DayOfWeek == 3).Entries.Single();
        Assert.Equal("102", entry.Cabinet);
    }

    [Fact]
    public async Task UpdateEntry_WithCabinetConflict_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var firstId = await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group2Id, seed.Teacher2Id, seed.Cabinet2Id, seed.Discipline2Id);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.CabinetId = seed.Cabinet2Id;

        var response = await client.PutAsJsonAsync($"api/schedule/{firstId}", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "cabinet");
    }

    [Fact]
    public async Task UpdateEntry_ForMissingEntry_ReturnsNotFound()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = await MethodistClientAsync(factory);

        var response = await client.PutAsJsonAsync($"api/schedule/99999", Request(seed, 3, seed.Group1Id));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RemainingHours_CountsScheduledLessons()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 6);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id, semesterNumber: 1);

        using var client = await MethodistClientAsync(factory);

        var response = await client.GetAsync(
            $"api/schedule/remaining-hours?groupId={seed.Group1Id}" +
            $"&disciplineId={seed.Discipline1Id}&semester=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<RemainingHoursDto>();
        Assert.NotNull(body);
        Assert.True(body!.HasPlan);
        Assert.Equal(6, body.PlannedHours);
        Assert.Equal(1, body.ScheduledHours);
        Assert.Equal(5, body.RemainingHours);
        Assert.Equal(1, body.LessonsScheduled);
        Assert.Equal(5, body.LessonsRemaining);
        Assert.Equal(1, body.HoursPerLesson);
    }

    [Fact]
    public async Task CreateEntry_OverCurriculumLimit_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 2);

        using var client = await MethodistClientAsync(factory);

        var first = Request(seed, day: 3, group: seed.Group1Id);
        Assert.Equal(
            HttpStatusCode.Created,
            (await client.PostAsJsonAsync("api/schedule", first)).StatusCode);

        var second = Request(seed, day: 4, group: seed.Group1Id);
        second.LessonId = seed.Lesson2Id;
        Assert.Equal(
            HttpStatusCode.Created,
            (await client.PostAsJsonAsync("api/schedule", second)).StatusCode);

        var third = Request(seed, day: 5, group: seed.Group1Id);
        var response = await client.PostAsJsonAsync("api/schedule", third);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        Assert.Contains("Превышен лимит часов", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task UpdateEntry_OverCurriculumLimit_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline2Id,
            seed.AdmissionYear, semester: 1, hours: 2);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline2Id);
        await ScheduleTestData.AddEntryAsync(
            factory, 5, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline2Id);
        var entryId = await ScheduleTestData.AddEntryAsync(
            factory, 4, seed.Lesson2Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 4, group: seed.Group1Id);
        request.LessonId = seed.Lesson2Id;
        request.DisciplineId = seed.Discipline2Id;

        var response = await client.PutAsJsonAsync($"api/schedule/{entryId}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        Assert.Contains("Превышен лимит часов", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task ScheduleCurriculum_ReturnsOnlyDisciplinesOfGroupPlan()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        var response = await client.GetAsync(
            $"api/schedule/curriculum?groupId={seed.Group1Id}&semester=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleCurriculumDto>();
        Assert.NotNull(body);
        Assert.True(body!.HasPlan);
        var discipline = Assert.Single(body.Disciplines);
        Assert.Equal(seed.Discipline1Id, discipline.DisciplineId);
        Assert.Equal("Математика", discipline.DisciplineName);
        Assert.Equal(4, discipline.PlannedHours);
        Assert.Equal(0, discipline.ScheduledHours);
        Assert.Equal(4, discipline.RemainingHours);
    }

    [Fact]
    public async Task ScheduleCurriculum_IgnoresEmptyDraftPlanWithHigherId()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        // Пользователь может создать пустой черновик плана на ту же
        // специальность и год. Он не должен перекрывать заполненный план.
        await ScheduleTestData.AddEmptyCurriculumAsync(
            factory, seed.SpecializationId, seed.AdmissionYear);

        using var client = await MethodistClientAsync(factory);

        var response = await client.GetAsync(
            $"api/schedule/curriculum?groupId={seed.Group1Id}&semester=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleCurriculumDto>();
        Assert.NotNull(body);
        Assert.True(body!.HasPlan);
        var discipline = Assert.Single(body.Disciplines);
        Assert.Equal(seed.Discipline1Id, discipline.DisciplineId);
    }

    [Fact]
    public async Task GroupSchedule_CanBeFilteredBySemester()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id, semesterNumber: 1);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson2Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline2Id, semesterNumber: 2);

        using var client = ApiTestHelpers.CreateClient(factory);

        var firstSemester = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}&semester=1");
        var secondSemester = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}&semester=2");

        Assert.NotNull(firstSemester);
        Assert.NotNull(secondSemester);
        Assert.Equal("Математика",
            Assert.Single(firstSemester!.Days.Single(d => d.DayOfWeek == 3).Entries).Discipline);
        Assert.Equal("Информатика",
            Assert.Single(secondSemester!.Days.Single(d => d.DayOfWeek == 3).Entries).Discipline);
    }

    [Fact]
    public async Task CorpusSchedule_WithoutSemester_ReturnsEntriesOfAllSemesters()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id, semesterNumber: 1);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson2Id, seed.Group1Id,
            seed.Teacher2Id, seed.Cabinet2Id, seed.Discipline2Id, semesterNumber: 2);

        using var client = ApiTestHelpers.CreateClient(factory);

        var corpus = await client.GetFromJsonAsync<CorpusScheduleDto>(
            $"api/schedule/corpus/{seed.CorpusId}?date={Wednesday}");

        Assert.NotNull(corpus);
        var group = corpus!.Groups.Single(g => g.GroupId == seed.Group1Id);
        Assert.Equal(2, group.Entries.Count);
        Assert.Contains(group.Entries, e => e.SemesterNumber == 1);
        Assert.Contains(group.Entries, e => e.SemesterNumber == 2);
    }

    [Fact]
    public async Task RemainingHours_IgnoresLessonsOfAnotherSemester()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 2);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id, semesterNumber: 2);

        using var client = await MethodistClientAsync(factory);

        var body = await client.GetFromJsonAsync<RemainingHoursDto>(
            $"api/schedule/remaining-hours?groupId={seed.Group1Id}" +
            $"&disciplineId={seed.Discipline1Id}&semester=1");

        Assert.NotNull(body);
        Assert.Equal(0, body!.ScheduledHours);
        Assert.Equal(2, body.RemainingHours);
    }

    [Fact]
    public async Task GroupSchedule_SeparatesSameWeekdayInDifferentWeeks()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        var firstWeek = new DateOnly(2026, 12, 2);  // среда
        var secondWeek = new DateOnly(2026, 12, 9); // следующая среда

        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id, date: firstWeek);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id, date: secondWeek);

        using var client = ApiTestHelpers.CreateClient(factory);

        var first = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date=2026-12-02");
        var second = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date=2026-12-09");

        Assert.NotNull(first);
        Assert.NotNull(second);

        var firstEntry = Assert.Single(first!.Days.Single(d => d.DayOfWeek == 3).Entries);
        var secondEntry = Assert.Single(second!.Days.Single(d => d.DayOfWeek == 3).Entries);

        // Каждая неделя показывает только свой урок, несмотря на одинаковый день недели.
        Assert.NotEqual(firstEntry.Id, secondEntry.Id);
    }

    [Fact]
    public async Task CreateEntry_StoresRequestedDate()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 4, group: seed.Group1Id);
        request.Date = new DateOnly(2026, 12, 10); // четверг

        var response = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.ScheduleEntries.SingleAsync();

        Assert.Equal(new DateOnly(2026, 12, 10), saved.Date);
        Assert.Equal(4, saved.DayOfWeek);
    }

    [Fact]
    public async Task DeleteEntry_RemovesLessonAndReturnsNotFoundOnRepeat()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var entryId = await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);

        var response = await client.DeleteAsync($"api/schedule/{entryId}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        Assert.DoesNotContain(
            schedule!.Days.SelectMany(day => day.Entries),
            entry => entry.Id == entryId);

        var repeat = await client.DeleteAsync($"api/schedule/{entryId}");
        Assert.Equal(HttpStatusCode.NotFound, repeat.StatusCode);
    }

    [Fact]
    public async Task CreateEntry_ForParallelSubgroupsOfSameGroup_Succeeds()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var (subgroup1, subgroup2) = await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);

        using var client = await MethodistClientAsync(factory);

        var first = Request(seed, day: 3, group: seed.Group1Id);
        first.SubgroupId = subgroup1;

        var second = Request(seed, day: 3, group: seed.Group1Id);
        second.SubgroupId = subgroup2;
        second.TeacherId = seed.Teacher2Id;
        second.CabinetId = seed.Cabinet2Id;

        Assert.Equal(
            HttpStatusCode.Created,
            (await client.PostAsJsonAsync("api/schedule", first)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Created,
            (await client.PostAsJsonAsync("api/schedule", second)).StatusCode);

        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        var entries = schedule!.Days.Single(d => d.DayOfWeek == 3).Entries;

        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, e => e.SubgroupId == subgroup1 && e.SubgroupNumber == "1");
        Assert.Contains(entries, e => e.SubgroupId == subgroup2 && e.SubgroupNumber == "2");
    }

    [Fact]
    public async Task CreateEntry_ForSubgroupWhenWholeGroupIsBusy_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var (subgroup1, _) = await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);

        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.SubgroupId = subgroup1;
        request.TeacherId = seed.Teacher2Id;
        request.CabinetId = seed.Cabinet2Id;

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "group");
    }

    [Fact]
    public async Task CreateEntry_ForWholeGroupWhenSubgroupIsBusy_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var (subgroup1, _) = await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);

        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id,
            subgroupId: subgroup1);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.TeacherId = seed.Teacher2Id;
        request.CabinetId = seed.Cabinet2Id;

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "group");
    }

    [Fact]
    public async Task CreateEntry_ForSubgroupOfAnotherGroup_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var (foreignSubgroup, _) = await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group2Id);

        using var client = await MethodistClientAsync(factory);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.SubgroupId = foreignSubgroup;

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        Assert.Contains("другой группе", body.GetProperty("message").GetString());
    }

    // --- M16: практика (УП/ПП/ППД) и экзамен ---

    [Fact]
    public async Task PlacePractice_FillsFreeLessonsWithLetters_AndSkipsOccupiedSlot()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, lessons[1], seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);
        var response = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "UP",
            SemesterNumber = 1
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var placement = await response.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>();
        Assert.NotNull(placement);
        Assert.Equal(7, placement!.PlacedCount);
        Assert.Equal(1, placement.SkippedCount);
        Assert.Equal(8, placement.TotalCount);

        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        var entries = schedule!.Days.Single(d => d.DayOfWeek == 3).Entries;
        Assert.Equal(8, entries.Count);

        var regular = Assert.Single(entries, e => !e.IsSpecial);
        Assert.Equal("Математика", regular.Discipline);

        var specials = entries.Where(e => e.IsSpecial).OrderBy(e => e.LessonNumber).ToList();
        Assert.Equal(7, specials.Count);
        Assert.DoesNotContain(entries, e => e.IsSpecial && e.LessonNumber == 1);
        foreach (var special in specials)
        {
            Assert.Equal("Practice", special.SpecialKind);
            Assert.Equal("UP", special.PracticeType);
            Assert.Equal("УП", special.PracticeTypeName);
            Assert.Equal("Практика · УП", special.SpecialLabel);
            Assert.Equal("ПРАКТИКА"[special.LessonNumber - 1].ToString(), special.Letter);
            Assert.True(string.IsNullOrEmpty(special.Teacher));
        }

        Assert.Equal("Р", specials.Single(s => s.LessonNumber == 2).Letter);
        Assert.Equal("А", specials.Single(s => s.LessonNumber == 8).Letter);
    }

    [Fact]
    public async Task PlaceExam_FillsSevenLessonsWithExamLetters_AndIgnoresBusyCabinetSlot()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        // Урок 2 группы 2 в той же аудитории не мешает экзамену у группы 1:
        // занятость учитывается только по самой группе.
        await ScheduleTestData.AddEntryAsync(
            factory, 3, lessons[2], seed.Group2Id,
            seed.Teacher2Id, seed.Cabinet1Id, seed.Discipline2Id);

        using var client = await MethodistClientAsync(factory);
        var response = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            SemesterNumber = 1
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var placement = await response.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>();
        Assert.NotNull(placement);
        Assert.Equal(7, placement!.PlacedCount);
        Assert.Equal(0, placement.SkippedCount);
        Assert.Equal(7, placement.TotalCount);

        var corpus = await client.GetFromJsonAsync<CorpusScheduleDto>(
            $"api/schedule/corpus/{seed.CorpusId}?date={Wednesday}");
        var group = corpus!.Groups.Single(g => g.GroupId == seed.Group1Id);
        var specials = group.Entries.OrderBy(e => e.LessonNumber).ToList();
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, specials.Select(e => e.LessonNumber));
        Assert.DoesNotContain(specials, e => e.LessonNumber == 8);

        foreach (var special in specials)
        {
            Assert.True(special.IsSpecial);
            Assert.Equal("Exam", special.SpecialKind);
            Assert.Equal("Экзамен", special.SpecialKindLabel);
            Assert.Equal("Математика", special.SpecialLabel);
            Assert.Equal(seed.Cabinet1Id, special.CabinetId);
            Assert.Equal("101", special.Cabinet);
            Assert.Equal("ЭКЗАМЕН"[special.LessonNumber - 1].ToString(), special.Letter);
            Assert.True(string.IsNullOrEmpty(special.PracticeType));
            Assert.Equal(seed.Discipline1Id, special.DisciplineId);
            Assert.Equal("Математика", special.Discipline);
            Assert.Equal(seed.Teacher1Id, special.TeacherId);
            Assert.False(string.IsNullOrWhiteSpace(special.Teacher));
            Assert.Empty(special.Assistants);
        }

        // Группа 2 со своим обычным уроком не затронута.
        var group2 = corpus.Groups.Single(g => g.GroupId == seed.Group2Id);
        Assert.Single(group2.Entries, e => !e.IsSpecial);
    }

    [Fact]
    public async Task PlaceExam_AsMethodologistAndAdmin_FillsSevenLessons()
    {
        foreach (var login in new[] { "methodist", "admin" })
        {
            using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
            var seed = await ScheduleTestData.AddAsync(factory);
            await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
            await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

            using var client = ApiTestHelpers.CreateClient(factory);
            var auth = await ApiTestHelpers.LoginAsync(client, login);
            client.WithBearer(auth.AccessToken);

            var response = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
            {
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Exam",
                CabinetId = seed.Cabinet1Id,
                DisciplineId = seed.Discipline1Id,
                TeacherId = seed.Teacher1Id,
                SemesterNumber = 1
            });

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var placement = await response.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>();
            Assert.Equal(7, placement!.PlacedCount);

            var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
                $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
            var specials = schedule!.Days.Single(d => d.DayOfWeek == 3).Entries
                .Where(e => e.IsSpecial)
                .OrderBy(e => e.LessonNumber)
                .ToList();
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, specials.Select(e => e.LessonNumber));
        }
    }

    [Fact]
    public async Task TeacherSchedule_IncludesSpecialEventsOfTeacherGroups()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        // Обычный урок преподавателя 1 с группой 1 в другой день недели.
        await ScheduleTestData.AddEntryAsync(
            factory, 4, lessons[1], seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet2Id, seed.Discipline1Id);

        using var client = await MethodistClientAsync(factory);
        var response = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var schedule = await client.GetFromJsonAsync<TeacherScheduleDto>(
            $"api/schedule/teacher/{seed.Teacher1Id}?date={Wednesday}");
        Assert.NotNull(schedule);
        var specials = schedule!.Days
            .Single(d => d.DayOfWeek == 3)
            .Entries
            .Where(e => e.IsSpecial)
            .OrderBy(e => e.LessonNumber)
            .ToList();
        Assert.Equal(7, specials.Count);
        Assert.All(specials, s => Assert.Equal("Математика", s.SpecialLabel));
        Assert.All(specials, s => Assert.Equal("Экзамен", s.SpecialKindLabel));
        Assert.All(specials, s => Assert.Equal(seed.Discipline1Id, s.DisciplineId));
        Assert.All(specials, s => Assert.Equal(seed.Teacher1Id, s.TeacherId));
        Assert.Equal("Э", specials[0].Letter);
        Assert.Contains(schedule.Days.Single(d => d.DayOfWeek == 4).Entries,
            e => !e.IsSpecial && e.TeacherId == seed.Teacher1Id);
    }

    [Fact]
    public async Task PlaceSpecial_ValidatesPayload_AndRequiresStaffRole()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        using var studentClient = ApiTestHelpers.CreateClient(factory);
        var studentAuth = await ApiTestHelpers.LoginAsync(studentClient, "student");
        studentClient.WithBearer(studentAuth.AccessToken);

        var forbidden = await studentClient.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Practice",
                PracticeType = "UP"
            });
        ApiTestHelpers.AssertForbidden(forbidden);

        var forbiddenDelete = await studentClient.DeleteAsync(
            $"api/schedule/special?date={Wednesday}&groupId={seed.Group1Id}&kind=Practice");
        ApiTestHelpers.AssertForbidden(forbiddenDelete);

        using var client = await MethodistClientAsync(factory);

        var badPractice = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "XX"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badPractice.StatusCode);

        var noCabinet = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam"
        });
        Assert.Equal(HttpStatusCode.BadRequest, noCabinet.StatusCode);

        var badKind = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Unknown"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);
    }

    [Fact]
    public async Task PlaceSpecial_WhenNoFreeLessons_ReturnsBadRequest_AndRemovalClearsEvent()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        using var client = await MethodistClientAsync(factory);
        var first = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "PPD",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var repeat = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "PP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, repeat.StatusCode);
        var repeatBody = await ApiTestHelpers.ReadJsonAsync(repeat);
        Assert.Contains("Нет свободных уроков", repeatBody.GetProperty("message").GetString());

        var scheduleBefore = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        Assert.Equal(8, scheduleBefore!.Days.Single(d => d.DayOfWeek == 3).Entries
            .Count(e => e.IsSpecial && e.PracticeType == "PPD"));

        var remove = await client.DeleteAsync(
            $"api/schedule/special?date={Wednesday}&groupId={seed.Group1Id}&kind=Practice");
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);

        var scheduleAfter = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        Assert.DoesNotContain(scheduleAfter!.Days.SelectMany(d => d.Entries), e => e.IsSpecial);

        var removeRepeat = await client.DeleteAsync(
            $"api/schedule/special?date={Wednesday}&groupId={seed.Group1Id}&kind=Practice");
        Assert.Equal(HttpStatusCode.NoContent, removeRepeat.StatusCode);
    }

    [Fact]
    public async Task CreateEntry_OverPracticeSlot_ReturnsGroupConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        using var client = await MethodistClientAsync(factory);
        var placed = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "PP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.LessonId = lessons[2];
        request.TeacherId = seed.Teacher2Id;
        request.CabinetId = seed.Cabinet2Id;

        var response = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        var conflict = Assert.Single(body!.Conflicts, c => c.Type == "group");
        Assert.Contains("Практика", conflict.Message);
    }

    [Fact]
    public async Task CreateEntry_OverExamCabinetSlot_ReturnsCabinetConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        using var client = await MethodistClientAsync(factory);
        var placed = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group2Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher2Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.LessonId = lessons[1];
        request.TeacherId = seed.Teacher1Id;
        request.CabinetId = seed.Cabinet1Id;

        var response = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        var conflict = Assert.Single(body!.Conflicts, c => c.Type == "cabinet");
        Assert.Contains("Экзамен", conflict.Message);
    }

    [Fact]
    public async Task SaveDraft_OverSpecialSlot_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        using var client = await MethodistClientAsync(factory);
        var placed = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "UP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);

        var request = Request(seed, day: 3, group: seed.Group1Id);
        request.LessonId = lessons[1];
        request.TeacherId = seed.Teacher2Id;
        request.CabinetId = seed.Cabinet2Id;

        var response = await client.PostAsJsonAsync("api/schedule/save-draft",
            new SaveDraftRequest { Lessons = new List<ScheduleEntryRequest> { request } });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        Assert.Contains(body!.Conflicts, c => c.Type == "group");
    }

    [Fact]
    public async Task PlaceExam_RequiresDisciplineAndTeacher()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        using var client = await MethodistClientAsync(factory);

        var noDiscipline = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            TeacherId = seed.Teacher1Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, noDiscipline.StatusCode);
        Assert.Contains("дисциплину",
            (await ApiTestHelpers.ReadJsonAsync(noDiscipline)).GetProperty("message").GetString());

        var badDiscipline = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = 999999,
            TeacherId = seed.Teacher1Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, badDiscipline.StatusCode);
        Assert.Contains("Дисциплина экзамена не найдена",
            (await ApiTestHelpers.ReadJsonAsync(badDiscipline)).GetProperty("message").GetString());

        var noTeacher = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, noTeacher.StatusCode);
        Assert.Contains("преподавателя",
            (await ApiTestHelpers.ReadJsonAsync(noTeacher)).GetProperty("message").GetString());

        var nonTeacher = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = 999999,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, nonTeacher.StatusCode);
        Assert.Contains("Преподаватель экзамена не найден",
            (await ApiTestHelpers.ReadJsonAsync(nonTeacher)).GetProperty("message").GetString());

        var badAssistant = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            AssistantIds = new List<int> { 999999 },
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, badAssistant.StatusCode);
        Assert.Contains("Ассистентом экзамена может быть только преподаватель",
            (await ApiTestHelpers.ReadJsonAsync(badAssistant)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task PlaceExam_SavesAssistantsAndExposesThemInSchedules()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        var assistant2Id = await ScheduleTestData.AddTeacherAsync(factory, "exec-assistant-2", "Сидорова");
        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            AssistantIds = new List<int> { seed.Teacher2Id, assistant2Id, seed.Teacher1Id },
            SemesterNumber = 1
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var placement = await response.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>();
        Assert.Equal(7, placement!.PlacedCount);

        var groupSchedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        var specials = groupSchedule!.Days.Single(d => d.DayOfWeek == 3).Entries
            .Where(e => e.IsSpecial)
            .OrderBy(e => e.LessonNumber)
            .ToList();
        Assert.Equal(7, specials.Count);
        Assert.All(specials, e =>
        {
            Assert.Equal(seed.Teacher1Id, e.TeacherId);
            Assert.Equal(seed.Discipline1Id, e.DisciplineId);
            Assert.Equal(new[] { seed.Teacher2Id, assistant2Id }, e.AssistantIds.OrderBy(id => id));
            Assert.Equal(2, e.Assistants.Count);
            Assert.Contains("Петров", e.Assistants[0] + e.Assistants[1]);
            Assert.Contains("Сидорова", e.Assistants[0] + e.Assistants[1]);
        });

        // Преподаватель и ассистенты экзамена видят его в личном расписании.
        var teacherSchedule = await client.GetFromJsonAsync<TeacherScheduleDto>(
            $"api/schedule/teacher/{seed.Teacher2Id}?date={Wednesday}");
        Assert.Equal(7, teacherSchedule!.Days.Single(d => d.DayOfWeek == 3).Entries
            .Count(e => e.IsSpecial && e.TeacherId == seed.Teacher1Id));
        var assistantSchedule = await client.GetFromJsonAsync<TeacherScheduleDto>(
            $"api/schedule/teacher/{assistant2Id}?date={Wednesday}");
        Assert.Equal(7, assistantSchedule!.Days.Single(d => d.DayOfWeek == 3).Entries
            .Count(e => e.IsSpecial && e.TeacherId == seed.Teacher1Id));
    }

    [Fact]
    public async Task PlaceExam_WhenStaffHasRegularLessonSameDay_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, lessons[1], seed.Group2Id,
            seed.Teacher2Id, seed.Cabinet2Id, seed.Discipline2Id);
        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            AssistantIds = new List<int> { seed.Teacher2Id },
            SemesterNumber = 1
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("уже есть уроки в этот день",
            (await ApiTestHelpers.ReadJsonAsync(response)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task PlaceExam_TwiceWithSameStaffSameDay_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        using var client = await MethodistClientAsync(factory);

        var first = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group2Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet2Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Contains("уже участвует в экзамене в этот день",
            (await ApiTestHelpers.ReadJsonAsync(second)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task CreateEntry_ForExamStaffSameDay_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        using var client = await MethodistClientAsync(factory);

        var exam = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            AssistantIds = new List<int> { seed.Teacher2Id },
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, exam.StatusCode);

        foreach (var staffId in new[] { seed.Teacher1Id, seed.Teacher2Id })
        {
            var request = Request(seed, day: 3, group: seed.Group2Id);
            request.LessonId = lessons[7];
            request.TeacherId = staffId;
            request.CabinetId = seed.Cabinet2Id;

            var response = await client.PostAsJsonAsync("api/schedule", request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("Преподаватель участвует в экзамене в этот день",
                (await ApiTestHelpers.ReadJsonAsync(response)).GetProperty("message").GetString());
        }
    }

    [Fact]
    public async Task CreateEntry_SameDayAsExamStaff_ReturnsTeacherConflictInDraft()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        using var client = await MethodistClientAsync(factory);

        var exam = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, exam.StatusCode);

        var request = Request(seed, day: 3, group: seed.Group2Id);
        request.LessonId = lessons[7];

        var response = await client.PostAsJsonAsync("api/schedule/save-draft",
            new SaveDraftRequest { Lessons = new List<ScheduleEntryRequest> { request } });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(body);
        var conflict = Assert.Single(body!.Conflicts, c => c.Type == "teacher");
        Assert.Contains("участвует в экзамене в этот день", conflict.Message);
    }

    [Fact]
    public async Task SetReplacement_AssignsAndRemoveReplacement_ClearsIt()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var entryId = await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);
        using var client = await MethodistClientAsync(factory);

        var setResponse = await client.PutAsJsonAsync(
            $"api/schedule/{entryId}/replacement", new ScheduleReplacementRequest { TeacherId = seed.Teacher2Id });
        Assert.Equal(HttpStatusCode.OK, setResponse.StatusCode);
        var body = await ApiTestHelpers.ReadJsonAsync(setResponse);
        Assert.Equal(entryId, body.GetProperty("id").GetInt32());
        Assert.Equal(seed.Teacher2Id, body.GetProperty("replacementTeacherId").GetInt32());

        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        var entry = Assert.Single(schedule!.Days.Single(d => d.DayOfWeek == 3).Entries);
        Assert.True(entry.IsReplacement);
        Assert.Equal(seed.Teacher1Id, entry.TeacherId);
        Assert.Equal(seed.Teacher2Id, entry.ReplacementTeacherId);
        Assert.Contains("Петров", entry.ReplacementTeacher);
        Assert.Contains("Иванова", entry.Teacher);

        // Заменяющий видит урок в личном расписании, в кабинете — раздел «Замены» и доп. часы.
        var teacherSchedule = await client.GetFromJsonAsync<TeacherScheduleDto>(
            $"api/schedule/teacher/{seed.Teacher2Id}?date={Wednesday}");
        var lessonEntry = Assert.Single(teacherSchedule!.Days.Single(d => d.DayOfWeek == 3).Entries);
        Assert.True(lessonEntry.IsReplacement);
        Assert.Equal(entryId, lessonEntry.Id);
        Assert.Equal(seed.Teacher1Id, lessonEntry.TeacherId);
        Assert.Equal(seed.Teacher2Id, lessonEntry.ReplacementTeacherId);

        var disciplinesResponse = await client.GetAsync($"api/teacher/{seed.Teacher2Id}/disciplines");
        Assert.Equal(HttpStatusCode.OK, disciplinesResponse.StatusCode);
        var disciplines = await ApiTestHelpers.ReadJsonAsync(disciplinesResponse);
        var replacement = Assert.Single(disciplines.GetProperty("replacements").EnumerateArray());
        Assert.Equal(entryId, replacement.GetProperty("entryId").GetInt32());
        Assert.Equal(seed.Discipline1Id, replacement.GetProperty("disciplineId").GetInt32());
        Assert.Equal("101", replacement.GetProperty("groupNumber").GetString());
        Assert.Equal("2026-12-02", replacement.GetProperty("date").GetString());
        Assert.Equal(1, replacement.GetProperty("lessonNumber").GetInt32());
        Assert.Equal("09:00", replacement.GetProperty("timeStart").GetString());
        Assert.Contains("Иванова", replacement.GetProperty("originalTeacher").GetString());
        var mathRow = Assert.Single(
            disciplines.GetProperty("disciplines").EnumerateArray(),
            d => d.GetProperty("disciplineId").GetInt32() == seed.Discipline1Id);
        Assert.Equal(1, mathRow.GetProperty("totalHours").GetInt32());
        Assert.Contains("101", mathRow.GetProperty("groups").EnumerateArray().Select(g => g.GetString()));

        // Снятие замены возвращает урок основному преподавателю.
        var deleteResponse = await client.DeleteAsync($"api/schedule/{entryId}/replacement");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var afterRemove = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        var cleared = Assert.Single(afterRemove!.Days.Single(d => d.DayOfWeek == 3).Entries);
        Assert.False(cleared.IsReplacement);
        Assert.Null(cleared.ReplacementTeacherId);

        var teacher2After = await client.GetFromJsonAsync<TeacherScheduleDto>(
            $"api/schedule/teacher/{seed.Teacher2Id}?date={Wednesday}");
        Assert.DoesNotContain(teacher2After!.Days.SelectMany(d => d.Entries), e => e.Id == entryId);

        // Повторное снятие и отсутствующий урок.
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.DeleteAsync($"api/schedule/{entryId}/replacement")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.DeleteAsync("api/schedule/999999/replacement")).StatusCode);
    }

    [Fact]
    public async Task SetReplacement_ValidatesTeacherAndSlotBusy()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var entryId = await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);
        using var client = await MethodistClientAsync(factory);

        var missing = await client.PutAsJsonAsync(
            "api/schedule/999999/replacement",
            new ScheduleReplacementRequest { TeacherId = seed.Teacher2Id });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var self = await client.PutAsJsonAsync(
            $"api/schedule/{entryId}/replacement",
            new ScheduleReplacementRequest { TeacherId = seed.Teacher1Id });
        Assert.Equal(HttpStatusCode.BadRequest, self.StatusCode);
        Assert.Contains("Нельзя заменить преподавателя им же",
            (await ApiTestHelpers.ReadJsonAsync(self)).GetProperty("message").GetString());

        var noTeacher = await client.PutAsJsonAsync(
            $"api/schedule/{entryId}/replacement",
            new ScheduleReplacementRequest { TeacherId = 999999 });
        Assert.Equal(HttpStatusCode.BadRequest, noTeacher.StatusCode);
        Assert.Contains("Заменяющий преподаватель не найден",
            (await ApiTestHelpers.ReadJsonAsync(noTeacher)).GetProperty("message").GetString());

        // Заменяющий занят в этом же слоте у другой группы.
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group2Id,
            seed.Teacher2Id, seed.Cabinet2Id, seed.Discipline2Id);
        var busy = await client.PutAsJsonAsync(
            $"api/schedule/{entryId}/replacement",
            new ScheduleReplacementRequest { TeacherId = seed.Teacher2Id });
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        var busyBody = await busy.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.Contains(busyBody!.Conflicts, c =>
            c.Type == "teacher" && c.Message.Contains("уже занят в это время"));

        // Заменяющий участвует в экзамене в этот день.
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var blockers = await db.ScheduleEntries.Where(e => e.TeacherId == seed.Teacher2Id).ToListAsync();
            db.ScheduleEntries.RemoveRange(blockers);
            await db.SaveChangesAsync();
        }
        var exam = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group2Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet2Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher2Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, exam.StatusCode);
        var inExam = await client.PutAsJsonAsync(
            $"api/schedule/{entryId}/replacement",
            new ScheduleReplacementRequest { TeacherId = seed.Teacher2Id });
        Assert.Equal(HttpStatusCode.BadRequest, inExam.StatusCode);
        Assert.Contains("Преподаватель участвует в экзамене в этот день",
            (await ApiTestHelpers.ReadJsonAsync(inExam)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task Replacement_OriginalTeacherBecomesFree_AndReplacementTeacherIsBusy()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        var entryId = await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id,
            seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);
        using var client = await MethodistClientAsync(factory);

        var set = await client.PutAsJsonAsync(
            $"api/schedule/{entryId}/replacement",
            new ScheduleReplacementRequest { TeacherId = seed.Teacher2Id });
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);

        // Заменяющий занят в этом слоте.
        var busyRequest = Request(seed, day: 3, group: seed.Group2Id);
        busyRequest.TeacherId = seed.Teacher2Id;
        busyRequest.CabinetId = seed.Cabinet2Id;
        var busy = await client.PostAsJsonAsync("api/schedule", busyRequest);
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        var busyBody = await busy.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        var conflict = Assert.Single(busyBody!.Conflicts, c => c.Type == "teacher");
        Assert.Contains("Петров", conflict.Message);

        // Основной преподаватель свободен, потому что урок ведёт заменяющий.
        var freeRequest = Request(seed, day: 3, group: seed.Group2Id);
        freeRequest.TeacherId = seed.Teacher1Id;
        freeRequest.CabinetId = seed.Cabinet2Id;
        var free = await client.PostAsJsonAsync("api/schedule", freeRequest);
        Assert.Equal(HttpStatusCode.Created, free.StatusCode);

        // Обновление урока сбрасывает замену.
        var update = Request(seed, day: 3, group: seed.Group1Id);
        update.LessonId = lessons[2];
        update.CabinetId = seed.Cabinet2Id;
        var updated = await client.PutAsJsonAsync($"api/schedule/{entryId}", update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={Wednesday}");
        var entry = Assert.Single(schedule!.Days.Single(d => d.DayOfWeek == 3).Entries);
        Assert.False(entry.IsReplacement);
        Assert.Null(entry.ReplacementTeacherId);
    }

    [Fact]
    public async Task GetCurriculum_ReturnsRealPracticesAndExamsOfSemester()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id, seed.AdmissionYear,
            semester: 1, hours: 30, code: "ОУД.01", isExam: true);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id, seed.AdmissionYear,
            semester: 1, hours: 10, code: "ОУД.02", isExam: true, curriculumId: curriculumId);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id, seed.AdmissionYear,
            semester: 1, hours: 5, code: "УП.01", curriculumId: curriculumId);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id, seed.AdmissionYear,
            semester: 1, hours: 4, code: "ПП.01", curriculumId: curriculumId);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id, seed.AdmissionYear,
            semester: 1, hours: 3, code: "ПДП.01", curriculumId: curriculumId);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id, seed.AdmissionYear,
            semester: 2, hours: 2, code: "УП.02", curriculumId: curriculumId);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline2Id, seed.AdmissionYear,
            semester: 1, hours: 0, code: "УП.03", curriculumId: curriculumId);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline2Id, seed.AdmissionYear,
            semester: 1, hours: 20, code: "ОГСЭ.01", curriculumId: curriculumId);

        using var client = await MethodistClientAsync(factory);
        var response = await client.GetAsync(
            $"api/schedule/curriculum?groupId={seed.Group1Id}&semester=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var plan = await response.Content.ReadFromJsonAsync<ScheduleCurriculumDto>();
        Assert.NotNull(plan);
        Assert.True(plan!.HasPlan);
        Assert.Equal(curriculumId, plan.CurriculumId);

        Assert.Equal(new[] { "UP", "PP", "PPD" },
            plan.Practices.Select(p => p.PracticeType));
        Assert.Equal(new[] { 5, 4, 3 }, plan.Practices.Select(p => p.Hours));
        Assert.All(plan.Practices, p =>
        {
            Assert.Equal(seed.Discipline1Id, p.DisciplineId);
            Assert.Equal("Математика", p.DisciplineName);
            Assert.Equal(1, p.SemesterNumber);
        });
        Assert.Equal("УП", plan.Practices[0].PracticeTypeName);
        Assert.Equal("ПП", plan.Practices[1].PracticeTypeName);
        Assert.Equal("ППД", plan.Practices[2].PracticeTypeName);

        var exam = Assert.Single(plan.Exams);
        Assert.Equal(seed.Discipline1Id, exam.DisciplineId);
        Assert.Equal("Математика", exam.DisciplineName);
        Assert.Equal("ОУД.01", exam.Code);
        Assert.Equal(1, exam.SemesterNumber);
        Assert.Equal(40, exam.Hours);

        var secondSemester = await client.GetFromJsonAsync<ScheduleCurriculumDto>(
            $"api/schedule/curriculum?groupId={seed.Group1Id}&semester=2");
        var practice = Assert.Single(secondSemester!.Practices);
        Assert.Equal("UP", practice.PracticeType);
        Assert.Equal("УП.02", practice.Code);
        Assert.Equal(2, practice.Hours);
        Assert.Empty(secondSemester.Exams);
    }

    [Fact]
    public async Task GetCurriculum_WithoutPlan_ReturnsEmptyPracticesAndExams()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = await MethodistClientAsync(factory);

        var plan = await client.GetFromJsonAsync<ScheduleCurriculumDto>(
            $"api/schedule/curriculum?groupId={seed.Group1Id}&semester=1");

        Assert.NotNull(plan);
        Assert.False(plan!.HasPlan);
        Assert.Empty(plan.Practices);
        Assert.Empty(plan.Exams);
    }

    [Fact]
    public async Task PlaceSpecial_ValidatesAgainstCurriculumPlan()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        using var client = await MethodistClientAsync(factory);

        var noPlan = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "UP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, noPlan.StatusCode);
        Assert.Contains("нет учебного плана",
            (await ApiTestHelpers.ReadJsonAsync(noPlan)).GetProperty("message").GetString());

        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);

        var wrongSemesterPractice = await client.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Practice",
                PracticeType = "UP",
                SemesterNumber = 2
            });
        Assert.Equal(HttpStatusCode.BadRequest, wrongSemesterPractice.StatusCode);
        Assert.Contains("нет практики УП в семестре 2",
            (await ApiTestHelpers.ReadJsonAsync(wrongSemesterPractice))
                .GetProperty("message").GetString());

        var notInPlanExam = await client.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Exam",
                CabinetId = seed.Cabinet1Id,
                DisciplineId = seed.Discipline2Id,
                TeacherId = seed.Teacher1Id,
                SemesterNumber = 1
            });
        Assert.Equal(HttpStatusCode.BadRequest, notInPlanExam.StatusCode);
        var notInPlanMessage =
            (await ApiTestHelpers.ReadJsonAsync(notInPlanExam)).GetProperty("message").GetString();
        Assert.Contains("Информатика", notInPlanMessage);
        Assert.Contains("не входит в учебный план", notInPlanMessage);

        var wrongSemesterExam = await client.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Exam",
                CabinetId = seed.Cabinet1Id,
                DisciplineId = seed.Discipline1Id,
                TeacherId = seed.Teacher1Id,
                SemesterNumber = 2
            });
        Assert.Equal(HttpStatusCode.BadRequest, wrongSemesterExam.StatusCode);
        var wrongSemesterMessage =
            (await ApiTestHelpers.ReadJsonAsync(wrongSemesterExam)).GetProperty("message").GetString();
        Assert.Contains("Математика", wrongSemesterMessage);
        Assert.Contains("не является экзаменом", wrongSemesterMessage);
        Assert.Contains("семестре 2", wrongSemesterMessage);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loads = await db.SemesterLoads.ToListAsync();
            foreach (var load in loads)
                load.IsExam = false;
            await db.SaveChangesAsync();
        }

        var nonExamDiscipline = await client.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Exam",
                CabinetId = seed.Cabinet1Id,
                DisciplineId = seed.Discipline1Id,
                TeacherId = seed.Teacher1Id,
                SemesterNumber = 1
            });
        Assert.Equal(HttpStatusCode.BadRequest, nonExamDiscipline.StatusCode);
        Assert.Contains("не является экзаменом в учебном плане группы в семестре 1",
            (await ApiTestHelpers.ReadJsonAsync(nonExamDiscipline))
                .GetProperty("message").GetString());
    }

    [Fact]
    public async Task PlaceSpecial_UpdateByEntryId_ReplacesEventAndKeepsOtherEvents()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        using var client = await MethodistClientAsync(factory);

        var created = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "UP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var initialEntries = await GetDayEntriesAsync(client, seed.Group1Id);
        Assert.Equal(8, initialEntries.Count);
        Assert.All(initialEntries, e =>
        {
            Assert.True(e.IsSpecial);
            Assert.Equal("Practice", e.SpecialKind);
            Assert.Equal("UP", e.PracticeType);
        });
        var oldPracticeIds = initialEntries.Select(e => e.Id).ToHashSet();

        var updated = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            EntryId = initialEntries[0].Id,
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "PP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var placement = await updated.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>();
        Assert.NotNull(placement);
        Assert.Equal(8, placement!.PlacedCount);
        Assert.Contains("Практика ПП", placement.Message);
        Assert.Contains("обновлено 8", placement.Message);

        var afterPracticeUpdate = await GetDayEntriesAsync(client, seed.Group1Id);
        Assert.Equal(8, afterPracticeUpdate.Count);
        Assert.All(afterPracticeUpdate, e =>
        {
            Assert.True(e.IsSpecial);
            Assert.Equal("Practice", e.SpecialKind);
            Assert.Equal("PP", e.PracticeType);
            Assert.Equal("ПП", e.PracticeTypeName);
        });
        Assert.DoesNotContain(afterPracticeUpdate, e => oldPracticeIds.Contains(e.Id));

        var cleared = await client.DeleteAsync(
            $"api/schedule/special?date={Wednesday}&groupId={seed.Group1Id}&kind=Practice");
        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);

        var examCreated = await client.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Exam",
                CabinetId = seed.Cabinet1Id,
                DisciplineId = seed.Discipline1Id,
                TeacherId = seed.Teacher1Id,
                SemesterNumber = 1
            });
        Assert.Equal(HttpStatusCode.Created, examCreated.StatusCode);
        var practiceAfterExam = await client.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Practice",
                PracticeType = "UP",
                SemesterNumber = 1
            });
        Assert.Equal(HttpStatusCode.Created, practiceAfterExam.StatusCode);
        var practicePlacement =
            await practiceAfterExam.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>();
        Assert.Equal(1, practicePlacement!.PlacedCount);

        var entriesBeforeExamUpdate = await GetDayEntriesAsync(client, seed.Group1Id);
        var examEntries = entriesBeforeExamUpdate
            .Where(e => e.IsSpecial && e.SpecialKind == "Exam")
            .ToList();
        Assert.Equal(7, examEntries.Count);
        var oldExamIds = examEntries.Select(e => e.Id).ToHashSet();

        var examUpdated = await client.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                EntryId = examEntries[0].Id,
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Exam",
                CabinetId = seed.Cabinet2Id,
                DisciplineId = seed.Discipline1Id,
                TeacherId = seed.Teacher2Id,
                SemesterNumber = 1
            });
        Assert.Equal(HttpStatusCode.OK, examUpdated.StatusCode);
        var examPlacement =
            await examUpdated.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>();
        Assert.Contains("Экзамен «Математика»", examPlacement!.Message);
        Assert.Contains("обновлено 7", examPlacement.Message);

        var entriesAfterExamUpdate = await GetDayEntriesAsync(client, seed.Group1Id);
        var newExamEntries = entriesAfterExamUpdate
            .Where(e => e.IsSpecial && e.SpecialKind == "Exam")
            .ToList();
        Assert.Equal(7, newExamEntries.Count);
        Assert.All(newExamEntries, e =>
        {
            Assert.Equal(seed.Cabinet2Id, e.CabinetId);
            Assert.Equal(seed.Teacher2Id, e.TeacherId);
            Assert.Equal("Математика", e.SpecialLabel);
            Assert.Equal("Экзамен", e.SpecialKindLabel);
        });
        Assert.DoesNotContain(newExamEntries, e => oldExamIds.Contains(e.Id));
        var keptPractice = Assert.Single(entriesAfterExamUpdate,
            e => e.IsSpecial && e.SpecialKind == "Practice");
        Assert.Equal("UP", keptPractice.PracticeType);
        Assert.Equal(8, keptPractice.LessonNumber);

        var missing = await client.PostAsJsonAsync("api/schedule/special",
            new ScheduleSpecialRequest
            {
                EntryId = 999999,
                Date = ScheduleTestData.WeekDate(3),
                GroupId = seed.Group1Id,
                Kind = "Practice",
                PracticeType = "UP",
                SemesterNumber = 1
            });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("Событие не найдено",
            (await ApiTestHelpers.ReadJsonAsync(missing)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task PlaceSpecial_Update_WhenValidationFails_KeepsOldEvent()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id, seed.AdmissionYear,
            semester: 1, hours: 2, code: "УП.01");
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        using var client = await MethodistClientAsync(factory);

        var created = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "UP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var oldEntries = await GetDayEntriesAsync(client, seed.Group1Id);
        Assert.Equal(8, oldEntries.Count);
        var oldIds = oldEntries.Select(e => e.Id).ToHashSet();

        var rejected = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            EntryId = oldEntries[0].Id,
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "PP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Contains("нет практики ПП в семестре 1",
            (await ApiTestHelpers.ReadJsonAsync(rejected)).GetProperty("message").GetString());

        var afterRejected = await GetDayEntriesAsync(client, seed.Group1Id);
        Assert.Equal(8, afterRejected.Count);
        Assert.All(afterRejected, e =>
        {
            Assert.True(e.IsSpecial);
            Assert.Equal("UP", e.PracticeType);
            Assert.Contains(e.Id, oldIds);
        });
    }

    [Fact]
    public async Task RemoveSpecial_ByEntryIdAndPracticeType_FiltersEvents()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);
        using var client = await MethodistClientAsync(factory);

        var exam = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            TeacherId = seed.Teacher1Id,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, exam.StatusCode);

        var practice = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "UP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, practice.StatusCode);

        var entries = await GetDayEntriesAsync(client, seed.Group1Id);
        Assert.Equal(8, entries.Count);
        var practiceEntry = Assert.Single(entries,
            e => e.IsSpecial && e.SpecialKind == "Practice");
        var examEntry = entries.First(e => e.IsSpecial && e.SpecialKind == "Exam");

        var wrongType = await client.DeleteAsync(
            $"api/schedule/special?date={Wednesday}&groupId={seed.Group1Id}" +
            "&kind=Practice&practiceType=PP");
        Assert.Equal(HttpStatusCode.NoContent, wrongType.StatusCode);
        var afterWrongType = await GetDayEntriesAsync(client, seed.Group1Id);
        Assert.Equal(8, afterWrongType.Count);
        Assert.Equal(7, afterWrongType.Count(e => e.IsSpecial && e.SpecialKind == "Exam"));
        Assert.Equal(1, afterWrongType.Count(e => e.IsSpecial && e.SpecialKind == "Practice"));

        var removePractice = await client.DeleteAsync(
            $"api/schedule/special?entryId={practiceEntry.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removePractice.StatusCode);
        var afterPractice = await GetDayEntriesAsync(client, seed.Group1Id);
        Assert.Equal(7, afterPractice.Count);
        Assert.All(afterPractice, e =>
        {
            Assert.True(e.IsSpecial);
            Assert.Equal("Exam", e.SpecialKind);
        });

        var removeExam = await client.DeleteAsync(
            $"api/schedule/special?entryId={examEntry.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removeExam.StatusCode);
        Assert.Empty(await GetDayEntriesAsync(client, seed.Group1Id));

        Assert.Equal(HttpStatusCode.NoContent,
            (await client.DeleteAsync($"api/schedule/special?entryId={examEntry.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.DeleteAsync("api/schedule/special?entryId=999999")).StatusCode);
    }

    [Fact]
    public async Task EditAndDeleteSpecial_AvailableToAdmin()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddSpecialCurriculumAsync(factory, seed);
        await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var plan = await client.GetFromJsonAsync<ScheduleCurriculumDto>(
            $"api/schedule/curriculum?groupId={seed.Group1Id}&semester=1");
        Assert.NotNull(plan);
        Assert.True(plan!.HasPlan);
        Assert.Equal(3, plan.Practices.Count);
        Assert.Single(plan.Exams);

        var created = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "UP",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var entries = await GetDayEntriesAsync(client, seed.Group1Id);
        var updated = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            EntryId = entries[0].Id,
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group1Id,
            Kind = "Practice",
            PracticeType = "PPD",
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var afterUpdate = await GetDayEntriesAsync(client, seed.Group1Id);
        Assert.Equal(8, afterUpdate.Count);
        Assert.All(afterUpdate, e => Assert.Equal("PPD", e.PracticeType));

        var removed = await client.DeleteAsync(
            $"api/schedule/special?entryId={afterUpdate[0].Id}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty(await GetDayEntriesAsync(client, seed.Group1Id));
    }

    private static async Task<List<ScheduleEntryDto>> GetDayEntriesAsync(
        HttpClient client,
        int groupId)
    {
        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{groupId}?date={Wednesday}");
        return schedule!.Days.Single(d => d.DayOfWeek == 3).Entries;
    }

    private static async Task<HttpClient> MethodistClientAsync(ApiFactory factory)
    {
        var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "methodist");
        client.WithBearer(auth.AccessToken);
        return client;
    }

    private static ScheduleEntryRequest Request(ScheduleSeed seed, int day, int group) => new()
    {
        Date = ScheduleTestData.WeekDate(day),
        DayOfWeek = day,
        LessonId = seed.Lesson1Id,
        GroupId = group,
        TeacherId = seed.Teacher1Id,
        CabinetId = seed.Cabinet1Id,
        DisciplineId = seed.Discipline1Id
    };
}
