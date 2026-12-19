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
        Assert.Equal(2, body.ScheduledHours);
        Assert.Equal(4, body.RemainingHours);
        Assert.Equal(1, body.LessonsScheduled);
        Assert.Equal(2, body.LessonsRemaining);
        Assert.Equal(2, body.HoursPerLesson);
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

        var response = await client.PostAsJsonAsync("api/schedule", second);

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
    public async Task PlaceExam_FillsSevenLessonsWithExamLetters_AndSkipsBusyCabinetSlot()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        // Занятый урок 2 в той же аудитории: экзамен должен его пропустить.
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
            SemesterNumber = 1
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var placement = await response.Content.ReadFromJsonAsync<ScheduleSpecialPlacementDto>();
        Assert.NotNull(placement);
        Assert.Equal(6, placement!.PlacedCount);
        Assert.Equal(1, placement.SkippedCount);
        Assert.Equal(7, placement.TotalCount);

        var corpus = await client.GetFromJsonAsync<CorpusScheduleDto>(
            $"api/schedule/corpus/{seed.CorpusId}?date={Wednesday}");
        var group = corpus!.Groups.Single(g => g.GroupId == seed.Group1Id);
        var specials = group.Entries.OrderBy(e => e.LessonNumber).ToList();
        Assert.Equal(new[] { 1, 3, 4, 5, 6, 7 }, specials.Select(e => e.LessonNumber));
        Assert.DoesNotContain(specials, e => e.LessonNumber == 2);
        Assert.DoesNotContain(specials, e => e.LessonNumber == 8);

        foreach (var special in specials)
        {
            Assert.True(special.IsSpecial);
            Assert.Equal("Exam", special.SpecialKind);
            Assert.Equal("Экзамен", special.SpecialLabel);
            Assert.Equal(seed.Cabinet1Id, special.CabinetId);
            Assert.Equal("101", special.Cabinet);
            Assert.Equal("ЭКЗАМЕН"[special.LessonNumber - 1].ToString(), special.Letter);
            Assert.True(string.IsNullOrEmpty(special.PracticeType));
            Assert.True(string.IsNullOrEmpty(special.Teacher));
        }

        // Группа 2 со своим обычным уроком не затронута.
        var group2 = corpus.Groups.Single(g => g.GroupId == seed.Group2Id);
        Assert.Single(group2.Entries, e => !e.IsSpecial);
    }

    [Fact]
    public async Task TeacherSchedule_IncludesSpecialEventsOfTeacherGroups()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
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
        Assert.All(specials, s => Assert.Equal("Экзамен", s.SpecialLabel));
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
        var lessons = await ScheduleTestData.EnsureEightLessonsAsync(factory, seed.CorpusId);

        using var client = await MethodistClientAsync(factory);
        var placed = await client.PostAsJsonAsync("api/schedule/special", new ScheduleSpecialRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            GroupId = seed.Group2Id,
            Kind = "Exam",
            CabinetId = seed.Cabinet1Id,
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
