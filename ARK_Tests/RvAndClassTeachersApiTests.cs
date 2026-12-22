using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using ARK_Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

/// <summary>
/// M17: дисциплина «Разговоры о важном» вне учебного плана, классные
/// руководители групп, часы РВ в кабинете преподавателя и автоматический
/// перевод групп на следующий курс.
/// </summary>
public class RvAndClassTeachersApiTests
{
    private const string Wednesday = "2026-12-02";

    [Fact]
    public async Task ClassTeachers_Crud_And_Rbac()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = await MethodistClientAsync(factory);

        var initial = await client.GetFromJsonAsync<List<ClassTeacherDto>>("api/class-teachers");
        Assert.NotNull(initial);
        Assert.Contains(initial!, g => g.GroupId == seed.Group1Id && !g.HasTeacher);

        var assign = await client.PutAsJsonAsync(
            $"api/class-teachers/{seed.Group1Id}", new { TeacherId = seed.Teacher1Id });
        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);
        var assigned = await assign.Content.ReadFromJsonAsync<ClassTeacherDto>();
        Assert.NotNull(assigned);
        Assert.Equal(seed.Teacher1Id, assigned!.TeacherId);
        Assert.False(string.IsNullOrWhiteSpace(assigned.TeacherName));

        // Повторное назначение заменяет прежнего классного руководителя.
        var replace = await client.PutAsJsonAsync(
            $"api/class-teachers/{seed.Group1Id}", new { TeacherId = seed.Teacher2Id });
        Assert.Equal(HttpStatusCode.OK, replace.StatusCode);

        var list = await client.GetFromJsonAsync<List<ClassTeacherDto>>("api/class-teachers");
        var group = Assert.Single(list!, g => g.GroupId == seed.Group1Id);
        Assert.Equal(seed.Teacher2Id, group.TeacherId);

        // Не-преподаватель не может быть классным руководителем.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var methodistId = await db.Users
                .Where(u => u.Role != null && u.Role.NameRole == "Methodologist")
                .Select(u => u.Id)
                .FirstAsync();

            var badRole = await client.PutAsJsonAsync(
                $"api/class-teachers/{seed.Group2Id}", new { TeacherId = methodistId });
            Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
        }

        var missingGroup = await client.PutAsJsonAsync(
            "api/class-teachers/999999", new { TeacherId = seed.Teacher1Id });
        Assert.Equal(HttpStatusCode.NotFound, missingGroup.StatusCode);

        var delete = await client.DeleteAsync($"api/class-teachers/{seed.Group1Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await client.GetFromJsonAsync<List<ClassTeacherDto>>("api/class-teachers");
        Assert.False(Assert.Single(afterDelete!, g => g.GroupId == seed.Group1Id).HasTeacher);

        // Преподаватель и аноним не имеют доступа к управлению.
        using var teacherClient = ApiTestHelpers.CreateClient(factory);
        var teacherAuth = await ApiTestHelpers.LoginAsync(teacherClient, "teacher");
        teacherClient.WithBearer(teacherAuth.AccessToken);
        var forbidden = await teacherClient.GetAsync("api/class-teachers");
        ApiTestHelpers.AssertForbidden(forbidden);

        using var anonymous = ApiTestHelpers.CreateClient(factory);
        var unauthorized = await anonymous.GetAsync("api/class-teachers");
        ApiTestHelpers.AssertUnauthorized(unauthorized);
    }

    [Fact]
    public async Task Rv_CanBeScheduledWithoutPlan_OnlyByClassTeacher()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var rvId = await AddRvDisciplineAsync(factory);

        // У группы есть учебный план, но «Разговоров о важном» в нём нет.
        await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);
        var assign = await client.PutAsJsonAsync(
            $"api/class-teachers/{seed.Group1Id}", new { TeacherId = seed.Teacher1Id });
        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);

        // Преподаватель, не являющийся классным руководителем, получает отказ.
        var notClassTeacher = await client.PostAsJsonAsync("api/schedule", new ScheduleEntryRequest
        {
            Date = DateOnly.Parse(Wednesday),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = seed.Group1Id,
            TeacherId = seed.Teacher2Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = rvId,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, notClassTeacher.StatusCode);
        var message = await notClassTeacher.Content.ReadAsStringAsync();
        Assert.Contains("классный руководитель", message, StringComparison.OrdinalIgnoreCase);

        // Классный руководитель может поставить РВ, несмотря на отсутствие
        // дисциплины в учебном плане и в нагрузке.
        var created = await client.PostAsJsonAsync("api/schedule", new ScheduleEntryRequest
        {
            Date = DateOnly.Parse(Wednesday),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = seed.Group1Id,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = rvId,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        // Второй урок другим кабинетом/звонком — часы суммируются.
        var second = await client.PostAsJsonAsync("api/schedule", new ScheduleEntryRequest
        {
            Date = DateOnly.Parse(Wednesday),
            DayOfWeek = 3,
            LessonId = seed.Lesson2Id,
            GroupId = seed.Group1Id,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet2Id,
            DisciplineId = rvId,
            SemesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        // Черновик с РВ тоже не проверяется по часам учебного плана.
        var draft = await client.PostAsJsonAsync("api/schedule/save-draft", new
        {
            lessons = new[]
            {
                new ScheduleEntryRequest
                {
                    Date = DateOnly.Parse("2026-12-03"),
                    DayOfWeek = 4,
                    LessonId = seed.Lesson1Id,
                    GroupId = seed.Group1Id,
                    TeacherId = seed.Teacher1Id,
                    CabinetId = seed.Cabinet1Id,
                    DisciplineId = rvId,
                    SemesterNumber = 1
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, draft.StatusCode);

        // Часы РВ: без плана, но с фактически поставленными уроками.
        var remaining = await client.GetFromJsonAsync<RemainingHoursDto>(
            $"api/schedule/remaining-hours?groupId={seed.Group1Id}&disciplineId={rvId}&semester=1");
        Assert.NotNull(remaining);
        Assert.False(remaining!.HasPlan);
        Assert.True(remaining.IsRv);
        Assert.Equal(6, remaining.ScheduledHours);
        Assert.Equal(3, remaining.LessonsScheduled);

        // Список преподавателей для РВ — только классный руководитель группы.
        var teachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={rvId}&groupId={seed.Group1Id}&lessonType=Theory&semester=1");
        Assert.NotNull(teachers);
        var only = Assert.Single(teachers!);
        Assert.Equal(seed.Teacher1Id, only.Id);

        var emptyForOtherGroup = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={rvId}&groupId={seed.Group2Id}&lessonType=Theory&semester=1");
        Assert.NotNull(emptyForOtherGroup);
        Assert.Empty(emptyForOtherGroup!);

        // В кабинете преподавателя часы РВ считаются по урокам: 3 урока × 2 ч.
        var teacherResponse = await client.GetAsync($"api/teacher/{seed.Teacher1Id}/disciplines");
        Assert.Equal(HttpStatusCode.OK, teacherResponse.StatusCode);
        var teacherJson = await ApiTestHelpers.ReadJsonAsync(teacherResponse);
        var rvRow = teacherJson.GetProperty("disciplines")
            .EnumerateArray()
            .Single(d => d.GetProperty("disciplineId").GetInt32() == rvId);
        Assert.True(rvRow.GetProperty("isRv").GetBoolean());
        Assert.Equal(6, rvRow.GetProperty("totalHours").GetInt32());
        Assert.Contains("101", rvRow.GetProperty("groups")
            .EnumerateArray()
            .Select(g => g.GetString()));
    }

    [Fact]
    public async Task Rv_SubgroupLesson_IsRejected()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var rvId = await AddRvDisciplineAsync(factory);
        var (subgroup1Id, _) = await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);

        using var client = await MethodistClientAsync(factory);
        await client.PutAsJsonAsync(
            $"api/class-teachers/{seed.Group1Id}", new { TeacherId = seed.Teacher1Id });

        var response = await client.PostAsJsonAsync("api/schedule", new ScheduleEntryRequest
        {
            Date = DateOnly.Parse(Wednesday),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = seed.Group1Id,
            SubgroupId = subgroup1Id,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = rvId,
            SemesterNumber = 1
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Rv_Discipline_IsProtectedFromDeleteAndRename()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var rvId = await AddRvDisciplineAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var disciplines = await client.GetAsync("api/disciplines");
        var json = await ApiTestHelpers.ReadJsonAsync(disciplines);
        var row = json.EnumerateArray().Single(d => d.GetProperty("id").GetInt32() == rvId);
        Assert.True(row.GetProperty("isRv").GetBoolean());

        var delete = await client.DeleteAsync($"api/disciplines/{rvId}");
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);

        var rename = await client.PutAsJsonAsync(
            $"api/disciplines/{rvId}", new { NameDiscipline = "Другое название" });
        Assert.Equal(HttpStatusCode.BadRequest, rename.StatusCode);

        var sameName = await client.PutAsJsonAsync(
            $"api/disciplines/{rvId}", new { NameDiscipline = "Разговоры о важном" });
        Assert.Equal(HttpStatusCode.OK, sameName.StatusCode);
    }

    [Fact]
    public async Task GroupProgression_AdvancesGroups_AndIsIdempotent()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        int groupAId, groupBId, groupCId;
        int course2Id, course3Id, course4Id;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var course1 = await db.Courses.OrderBy(c => c.Id).FirstAsync();
            var course2 = new Course { NameCourse = "2 курс" };
            var course3 = new Course { NameCourse = "3 курс" };
            var course4 = new Course { NameCourse = "4 курс" };
            db.Courses.AddRange(course2, course3, course4);

            var groupA = new Group
            {
                NumberGroup = "102",
                CorpusId = seed.CorpusId,
                SpecializationId = seed.SpecializationId,
                CourseId = course1.Id,
                YearAdmission = new DateTime(2026, 9, 1)
            };
            var groupB = new Group
            {
                NumberGroup = "202",
                CorpusId = seed.CorpusId,
                SpecializationId = seed.SpecializationId,
                CourseId = course2.Id,
                YearAdmission = new DateTime(2025, 9, 1)
            };
            var groupC = new Group
            {
                NumberGroup = "302",
                CorpusId = seed.CorpusId,
                SpecializationId = seed.SpecializationId,
                CourseId = course3.Id,
                YearAdmission = new DateTime(2024, 9, 1)
            };
            db.Groups.AddRange(groupA, groupB, groupC);
            await db.SaveChangesAsync();

            groupAId = groupA.Id;
            groupBId = groupB.Id;
            groupCId = groupC.Id;
            course2Id = course2.Id;
            course3Id = course3.Id;
            course4Id = course4.Id;
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Внутри того же учебного года перевод не срабатывает.
            var inSameYear = await GroupProgressionService.AdvanceAsync(
                db, new DateOnly(2027, 6, 15));
            Assert.Equal(0, inSameYear);

            // С 1 сентября 2027 года группы переходят на следующий курс.
            // Вместе с ними переходят и две группы из базового сида (набор 2026).
            var advanced = await GroupProgressionService.AdvanceAsync(
                db, new DateOnly(2027, 9, 1));
            Assert.Equal(5, advanced);
            Assert.Equal("202",
                (await db.Groups.FirstAsync(g => g.Id == seed.Group2Id)).NumberGroup);

            var a = await db.Groups.FirstAsync(g => g.Id == groupAId);
            var b = await db.Groups.FirstAsync(g => g.Id == groupBId);
            var c = await db.Groups.FirstAsync(g => g.Id == groupCId);
            Assert.Equal("202", a.NumberGroup);
            Assert.Equal(course2Id, a.CourseId);
            Assert.Equal("302", b.NumberGroup);
            Assert.Equal(course3Id, b.CourseId);
            Assert.Equal("402", c.NumberGroup);
            Assert.Equal(course4Id, c.CourseId);

            // Повторный запуск идемпотентен.
            var again = await GroupProgressionService.AdvanceAsync(
                db, new DateOnly(2027, 12, 1));
            Assert.Equal(0, again);
            Assert.Equal("202", (await db.Groups.FirstAsync(g => g.Id == groupAId)).NumberGroup);
        }
    }

    [Fact]
    public void GroupProgression_Helpers_WorkAsExpected()
    {
        Assert.Equal(new DateOnly(2026, 9, 1),
            GroupProgressionService.GetAcademicYearStart(new DateOnly(2027, 1, 15)));
        Assert.Equal(new DateOnly(2026, 9, 1),
            GroupProgressionService.GetAcademicYearStart(new DateOnly(2026, 9, 1)));

        Assert.Equal(3, GroupProgressionService.CalculateExpectedCourse(
            new DateTime(2025, 9, 1), new DateOnly(2027, 9, 1)));
        Assert.Null(GroupProgressionService.CalculateExpectedCourse(
            new DateTime(2020, 9, 1), new DateOnly(2027, 9, 1)));

        Assert.Equal("202", GroupProgressionService.AdvanceGroupNumber("102", 2));
        Assert.Equal("ИС-302", GroupProgressionService.AdvanceGroupNumber("ИС-102", 3));
        Assert.Equal("без цифр", GroupProgressionService.AdvanceGroupNumber("без цифр", 2));
    }

    private static async Task<int> AddRvDisciplineAsync(ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rv = new Discipline { NameDiscipline = "Разговоры о важном", IsRv = true };
        db.Disciplines.Add(rv);
        await db.SaveChangesAsync();
        return rv.Id;
    }

    private static async Task<HttpClient> MethodistClientAsync(ApiFactory factory)
    {
        var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "methodist");
        client.WithBearer(auth.AccessToken);
        return client;
    }

    private sealed record TeacherLookup(int Id, string FullName);
}
