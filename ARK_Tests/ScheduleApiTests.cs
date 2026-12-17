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
