using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

/// <summary>
/// Нагрузка преподавателей: закрепление дисциплин плана за преподавателем
/// и фильтрация списка преподавателей в редакторе расписания.
/// </summary>
public class WorkloadsApiTests
{
    [Fact]
    public async Task CreateWorkload_FiltersTeachersByDiscipline()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<WorkloadDto>();
        Assert.NotNull(created);
        Assert.Equal(seed.Teacher1Id, created!.TeacherId);
        Assert.Equal(seed.Discipline1Id, created.DisciplineId);
        Assert.Equal("Математика", created.DisciplineName);

        var all = await client.GetFromJsonAsync<List<TeacherLookup>>("api/lookups/teachers");
        Assert.NotNull(all);
        var totalTeachers = all!.Count;
        Assert.True(totalTeachers >= 2);

        var filtered = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}");
        Assert.NotNull(filtered);
        Assert.Contains(filtered!, teacher => teacher.Id == seed.Teacher1Id);

        // Закреплённый преподаватель не должен предлагаться для чужой дисциплины.
        var otherDiscipline = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline2Id}");
        Assert.NotNull(otherDiscipline);
        Assert.DoesNotContain(otherDiscipline!, teacher => teacher.Id == seed.Teacher1Id);
        Assert.Contains(otherDiscipline!, teacher => teacher.Id == seed.Teacher2Id);

        var delete = await client.DeleteAsync($"api/workloads/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline2Id}");
        Assert.NotNull(afterDelete);
        Assert.Equal(totalTeachers, afterDelete!.Count);
    }

    [Fact]
    public async Task BoundTeacher_CannotBeScheduledForAnotherDiscipline()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        var workload = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId
        });
        Assert.Equal(HttpStatusCode.Created, workload.StatusCode);

        var request = new ScheduleEntryRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = seed.Group1Id,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline2Id,
            SemesterNumber = 1
        };

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("не закреплён", body);

        request.DisciplineId = seed.Discipline1Id;
        var allowed = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
    }

    [Fact]
    public async Task CreateWorkload_ReturnsAllTeachersWhenDisciplineHasNoBinding()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);

        var teachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline2Id}");

        Assert.NotNull(teachers);
        Assert.True(teachers!.Count >= 2);
    }

    [Fact]
    public async Task CreateWorkload_Duplicate_ReturnsConflict()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = await MethodistClientAsync(factory);

        var request = new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id
        };

        var first = await client.PostAsJsonAsync("api/workloads", request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await client.PostAsJsonAsync("api/workloads", request);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task WorkloadCurriculumName_UsesSpecializationCodeInsteadOfId()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var curriculum = await db.Curricula.SingleAsync(c => c.Id == curriculumId);
            curriculum.Name = null;
            await db.SaveChangesAsync();
        }

        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var expected = $"09.02.07 · {seed.AdmissionYear}";
        var created = await response.Content.ReadFromJsonAsync<WorkloadDto>();
        Assert.NotNull(created);
        Assert.Equal(expected, created!.CurriculumName);

        var list = await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads");
        Assert.NotNull(list);
        var listed = Assert.Single(list!);
        Assert.Equal(expected, listed.CurriculumName);
    }

    [Fact]
    public async Task WorkloadBinding_OverridesSpecializationInLookupAndSchedule()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var other = await AddGroupWithOtherSpecializationAsync(factory, seed);

        using var client = await MethodistClientAsync(factory);

        var specialization = await client.PostAsJsonAsync("api/workloads/specializations",
            new TeacherSpecializationRequest
            {
                TeacherId = seed.Teacher1Id,
                SpecializationId = seed.SpecializationId
            });
        Assert.Equal(HttpStatusCode.Created, specialization.StatusCode);

        var workload = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id
        });
        Assert.Equal(HttpStatusCode.Created, workload.StatusCode);

        // Явное закрепление дисциплины важнее допуска по специальности.
        var teachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={other.GroupId}");
        Assert.NotNull(teachers);
        Assert.Contains(teachers!, teacher => teacher.Id == seed.Teacher1Id);

        var request = new ScheduleEntryRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = other.GroupId,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            SemesterNumber = 1
        };

        var response = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task GenerateDraft_UsesWorkloadBoundTeacherOutsideSpecialization()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var other = await AddGroupWithOtherSpecializationAsync(factory, seed);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, other.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 4);

        using var client = await MethodistClientAsync(factory);

        foreach (var teacherId in new[] { seed.Teacher1Id, seed.Teacher2Id })
        {
            var specialization = await client.PostAsJsonAsync("api/workloads/specializations",
                new TeacherSpecializationRequest
                {
                    TeacherId = teacherId,
                    SpecializationId = seed.SpecializationId
                });
            Assert.Equal(HttpStatusCode.Created, specialization.StatusCode);
        }

        var workload = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId
        });
        Assert.Equal(HttpStatusCode.Created, workload.StatusCode);

        var response = await client.PostAsJsonAsync("api/schedule/generate-draft", new
        {
            groupId = other.GroupId,
            semesterNumber = 1
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var draft = await response.Content.ReadFromJsonAsync<GenerateDraftResponse>();
        Assert.NotNull(draft);
        Assert.Empty(draft!.FailedLessons);
        Assert.Equal(4, draft.GeneratedLessons.Count);
        Assert.All(draft.GeneratedLessons, lesson =>
            Assert.Equal(seed.Teacher1Id, lesson.TeacherId));
    }

    [Fact]
    public async Task TeacherSpecialization_FiltersTeachersByGroupSpecialization()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var other = await AddGroupWithOtherSpecializationAsync(factory, seed);
        var otherGroupId = other.GroupId;

        using var client = await MethodistClientAsync(factory);

        var created = await client.PostAsJsonAsync("api/workloads/specializations",
            new TeacherSpecializationRequest
            {
                TeacherId = seed.Teacher1Id,
                SpecializationId = seed.SpecializationId
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var binding = await created.Content.ReadFromJsonAsync<TeacherSpecializationDto>();
        Assert.NotNull(binding);
        Assert.Equal(seed.Teacher1Id, binding!.TeacherId);
        Assert.Equal(seed.SpecializationId, binding.SpecializationId);

        var duplicate = await client.PostAsJsonAsync("api/workloads/specializations",
            new TeacherSpecializationRequest
            {
                TeacherId = seed.Teacher1Id,
                SpecializationId = seed.SpecializationId
            });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var byTeacher = await client.GetFromJsonAsync<List<TeacherSpecializationDto>>(
            $"api/workloads/specializations?teacherId={seed.Teacher1Id}");
        Assert.NotNull(byTeacher);
        Assert.Single(byTeacher!);

        var allowed = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}");
        Assert.NotNull(allowed);
        Assert.Contains(allowed!, teacher => teacher.Id == seed.Teacher1Id);

        var blocked = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={otherGroupId}");
        Assert.NotNull(blocked);
        Assert.DoesNotContain(blocked!, teacher => teacher.Id == seed.Teacher1Id);

        var delete = await client.DeleteAsync(
            $"api/workloads/specializations/{binding.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={otherGroupId}");
        Assert.NotNull(afterDelete);
        Assert.Contains(afterDelete!, teacher => teacher.Id == seed.Teacher1Id);
    }

    [Fact]
    public async Task TeacherSpecialization_BlocksSchedulingForAnotherSpecialization()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var other = await AddGroupWithOtherSpecializationAsync(factory, seed);
        var otherGroupId = other.GroupId;

        using var client = await MethodistClientAsync(factory);

        var created = await client.PostAsJsonAsync("api/workloads/specializations",
            new TeacherSpecializationRequest
            {
                TeacherId = seed.Teacher1Id,
                SpecializationId = seed.SpecializationId
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var request = new ScheduleEntryRequest
        {
            Date = ScheduleTestData.WeekDate(3),
            DayOfWeek = 3,
            LessonId = seed.Lesson1Id,
            GroupId = otherGroupId,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id,
            SemesterNumber = 1
        };

        var response = await client.PostAsJsonAsync("api/schedule", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("специальностью", body);

        request.GroupId = seed.Group1Id;
        var allowed = await client.PostAsJsonAsync("api/schedule", request);
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
    }

    [Fact]
    public async Task CreateWorkload_ForSubgroupedDiscipline_DoublesPracticalHours()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 30, labs: 30, isSubgrouped: true);

        using var client = await MethodistClientAsync(factory);

        var request = new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            TotalQuantityHours = 30
        };

        var response = await client.PostAsJsonAsync("api/workloads", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<WorkloadDto>();
        Assert.NotNull(created);
        Assert.Equal(60, created!.TotalQuantityHours);
        Assert.True(created.IsSubgrouped);
        Assert.Equal(30, created.PracticalHours);
        Assert.Equal(30, created.BaseHours);
        Assert.Contains("60 ч.", created.HoursLabel);
        Assert.Contains("по подгруппам", created.HoursLabel);

        var list = await client.GetFromJsonAsync<List<WorkloadDto>>(
            $"api/workloads?teacherId={seed.Teacher1Id}");
        Assert.NotNull(list);
        var listed = Assert.Single(list!);
        Assert.Equal(60, listed.TotalQuantityHours);
        Assert.True(listed.IsSubgrouped);
        Assert.Contains("по подгруппам", listed.HoursLabel);

        var teacherResponse = await client.GetAsync(
            $"api/teacher/{seed.Teacher1Id}/disciplines");
        Assert.Equal(HttpStatusCode.OK, teacherResponse.StatusCode);
        var teacherJson = await ApiTestHelpers.ReadJsonAsync(teacherResponse);
        var discipline = teacherJson.GetProperty("disciplines")
            .EnumerateArray()
            .Single(d => d.GetProperty("disciplineId").GetInt32() == seed.Discipline1Id);
        Assert.Equal(60, discipline.GetProperty("totalHours").GetInt32());
        Assert.True(discipline.GetProperty("isSubgrouped").GetBoolean());
        Assert.Contains("по подгруппам", discipline.GetProperty("hoursLabel").GetString());
        Assert.Contains("по подгруппам", discipline.GetProperty("subgroupMarker").GetString());
    }

    [Fact]
    public async Task CreateWorkload_ForNonSubgroupedDiscipline_KeepsPracticalHours()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 30, labs: 30, isSubgrouped: false);

        using var client = await MethodistClientAsync(factory);

        var response = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            TotalQuantityHours = 30
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<WorkloadDto>();
        Assert.NotNull(created);
        Assert.Equal(30, created!.TotalQuantityHours);
        Assert.False(created.IsSubgrouped);
        Assert.Equal("30 ч.", created.HoursLabel);
        Assert.DoesNotContain("по подгруппам", created.HoursLabel);
        Assert.Equal(string.Empty, created.SubgroupMarker);
    }

    [Fact]
    public async Task GetWorkloads_ReflectsCurriculumSubgroupFlagChanges()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 30, labs: 30, isSubgrouped: false);

        using var client = await MethodistClientAsync(factory);

        var createdResponse = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id
        });
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);

        var before = Assert.Single(
            (await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads"))!);
        Assert.Equal(30, before.TotalQuantityHours);
        Assert.False(before.IsSubgrouped);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var item = await db.CurriculumItems.SingleAsync(i =>
                i.CurriculumId == curriculumId && i.DisciplineId == seed.Discipline1Id);
            item.IsSubgrouped = true;
            await db.SaveChangesAsync();
        }

        var after = Assert.Single(
            (await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads"))!);
        Assert.Equal(60, after.TotalQuantityHours);
        Assert.True(after.IsSubgrouped);
        Assert.Contains("по подгруппам", after.HoursLabel);
    }

    [Fact]
    public async Task CreateWorkload_SplitsTheoryAndPracticeBySubgroups()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacher3Id = await ScheduleTestData.AddTeacherAsync(
            factory, "schedule-teacher-3", "Сидоров", "Сергей", "Петрович");
        var (subgroup1Id, subgroup2Id) =
            await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 80,
            labs: 30, isSubgrouped: true, theory: 20);

        using var client = await MethodistClientAsync(factory);

        var theory = await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher1Id, curriculumId, seed.Group1Id, "Theory", null);
        Assert.Equal("Теория — 20 ч (вся группа)", theory.HoursLabel);
        Assert.Equal(20, theory.TotalQuantityHours);
        Assert.Equal("Theory", theory.LessonType);
        Assert.Equal("Теория", theory.LessonTypeName);
        Assert.True(theory.IsSubgrouped);

        var practice1 = await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher2Id, curriculumId, seed.Group1Id, "Practice", subgroup1Id);
        Assert.Equal("Практика — 30 ч (подгруппа 1)", practice1.HoursLabel);
        Assert.Equal(30, practice1.TotalQuantityHours);
        Assert.Equal(subgroup1Id, practice1.SubgroupId);
        Assert.Equal("1", practice1.SubgroupNumber);

        var practice2 = await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, teacher3Id, curriculumId, seed.Group1Id, "Practice", subgroup2Id);
        Assert.Equal("Практика — 30 ч (подгруппа 2)", practice2.HoursLabel);
        Assert.Equal(30, practice2.TotalQuantityHours);
        Assert.Equal("2", practice2.SubgroupNumber);

        var list = await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads");
        Assert.NotNull(list);
        Assert.Equal(3, list!.Count);
        Assert.Equal(80, list.Sum(w => w.TotalQuantityHours ?? 0));
        Assert.Contains(list, w => w.HoursLabel == "Теория — 20 ч (вся группа)");
        Assert.Contains(list, w => w.HoursLabel == "Практика — 30 ч (подгруппа 1)");
        Assert.Contains(list, w => w.HoursLabel == "Практика — 30 ч (подгруппа 2)");

        var theoryTeachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&lessonType=Theory");
        Assert.Equal(new[] { seed.Teacher1Id }, theoryTeachers!.Select(t => t.Id));

        var subgroup1Teachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&subgroupId={subgroup1Id}&lessonType=Practice");
        Assert.Equal(new[] { seed.Teacher2Id }, subgroup1Teachers!.Select(t => t.Id));

        var subgroup2Teachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&subgroupId={subgroup2Id}&lessonType=Practice");
        Assert.Equal(new[] { teacher3Id }, subgroup2Teachers!.Select(t => t.Id));
    }

    [Fact]
    public async Task LookupTeachers_TypedFilter_WhenNobodyBound_ReturnsEmptyList()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);

        var teachers = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&lessonType=Theory");
        Assert.NotNull(teachers);
        Assert.Empty(teachers!);
    }

    [Fact]
    public async Task CreateWorkload_OverLimitByLessonTypeAndSubgroup_IsRejected()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacher3Id = await ScheduleTestData.AddTeacherAsync(
            factory, "schedule-teacher-3", "Сидоров", "Сергей", "Петрович");
        var (subgroup1Id, _) =
            await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 80,
            labs: 30, isSubgrouped: true, theory: 20);

        using var client = await MethodistClientAsync(factory);

        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher1Id, curriculumId, seed.Group1Id, "Theory", null);

        var secondTheory = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher2Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Theory",
            TotalQuantityHours = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, secondTheory.StatusCode);
        Assert.Contains("Превышен лимит часов", await secondTheory.Content.ReadAsStringAsync());

        var practiceWithoutSubgroup = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher2Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Practice"
        });
        Assert.Equal(HttpStatusCode.BadRequest, practiceWithoutSubgroup.StatusCode);
        Assert.Contains("выберите подгруппу", await practiceWithoutSubgroup.Content.ReadAsStringAsync());

        var overPractice = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher2Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Practice",
            SubgroupId = subgroup1Id,
            TotalQuantityHours = 31
        });
        Assert.Equal(HttpStatusCode.BadRequest, overPractice.StatusCode);
        var overBody = await overPractice.Content.ReadAsStringAsync();
        Assert.Contains("Превышен лимит часов", overBody);
        Assert.Contains("подгруппы 1", overBody);

        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher2Id, curriculumId, seed.Group1Id, "Practice", subgroup1Id);

        var cumulative = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = teacher3Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Practice",
            SubgroupId = subgroup1Id,
            TotalQuantityHours = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, cumulative.StatusCode);
        Assert.Contains("Превышен лимит часов", await cumulative.Content.ReadAsStringAsync());

        var list = await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads");
        Assert.NotNull(list);
        Assert.Equal(2, list!.Count);
        Assert.Equal(50, list.Sum(w => w.TotalQuantityHours ?? 0));
    }

    [Fact]
    public async Task CreateWorkload_NonSubgroupedPractice_IsWholeGroupOnly()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var (subgroup1Id, _) =
            await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 50,
            labs: 30, isSubgrouped: false, theory: 20);

        using var client = await MethodistClientAsync(factory);

        var practiceWithSubgroup = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Practice",
            SubgroupId = subgroup1Id
        });
        Assert.Equal(HttpStatusCode.BadRequest, practiceWithSubgroup.StatusCode);
        Assert.Contains("не делится на подгруппы", await practiceWithSubgroup.Content.ReadAsStringAsync());

        var theoryWithSubgroup = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Theory",
            SubgroupId = subgroup1Id
        });
        Assert.Equal(HttpStatusCode.BadRequest, theoryWithSubgroup.StatusCode);
        Assert.Contains("подгруппа не указывается", await theoryWithSubgroup.Content.ReadAsStringAsync());

        var theory = await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher1Id, curriculumId, seed.Group1Id, "Theory", null);
        Assert.Equal("Теория — 20 ч (вся группа)", theory.HoursLabel);

        var practice = await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher2Id, curriculumId, seed.Group1Id, "Practice", null);
        Assert.Equal("Практика — 30 ч (вся группа)", practice.HoursLabel);
    }

    [Fact]
    public async Task CreateTypedWorkload_SameDisciplineInAnotherGroup_SharesPlanButNotGroupLimitOrDuplicate()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacher3Id = await ScheduleTestData.AddTeacherAsync(
            factory, "schedule-teacher-3", "Сидоров", "Сергей", "Петрович");
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 80,
            labs: 30, isSubgrouped: true, theory: 20);

        int secondGroupId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var source = await db.Groups.AsNoTracking().FirstAsync(g => g.Id == seed.Group1Id);
            var secondGroup = new Group
            {
                NumberGroup = "102",
                CorpusId = source.CorpusId,
                SpecializationId = source.SpecializationId,
                CourseId = source.CourseId,
                YearAdmission = source.YearAdmission
            };
            db.Groups.Add(secondGroup);
            await db.SaveChangesAsync();
            secondGroupId = secondGroup.Id;
        }

        using var client = await MethodistClientAsync(factory);

        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher1Id, curriculumId, seed.Group1Id, "Theory", null);

        var secondGroupTheory = await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher2Id, curriculumId, secondGroupId, "Theory", null);
        Assert.Equal(20, secondGroupTheory.TotalQuantityHours);
        Assert.Equal(secondGroupId, secondGroupTheory.GroupId);

        var duplicateInFirstGroup = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Theory"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicateInFirstGroup.StatusCode);
        Assert.Contains("уже закреплён", await duplicateInFirstGroup.Content.ReadAsStringAsync());

        var list = await client.GetFromJsonAsync<List<WorkloadDto>>("api/workloads");
        Assert.NotNull(list);
        Assert.Equal(2, list!.Count);
        Assert.Contains(list, w => w.GroupId == seed.Group1Id && w.TeacherId == seed.Teacher1Id);
        Assert.Contains(list, w => w.GroupId == secondGroupId && w.TeacherId == seed.Teacher2Id);
        Assert.DoesNotContain(list, w => w.TeacherId == teacher3Id);
    }

    [Fact]
    public async Task ScheduleValidation_EnforcesTypedWorkloadBindingBySubgroupAndTheory()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacher3Id = await ScheduleTestData.AddTeacherAsync(
            factory, "schedule-teacher-3", "Сидоров", "Сергей", "Петрович");
        var (subgroup1Id, subgroup2Id) =
            await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 80,
            labs: 30, isSubgrouped: true, theory: 20);

        using var client = await MethodistClientAsync(factory);

        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher1Id, curriculumId, seed.Group1Id, "Theory", null);
        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher2Id, curriculumId, seed.Group1Id, "Practice", subgroup1Id);
        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, teacher3Id, curriculumId, seed.Group1Id, "Practice", subgroup2Id);

        var theoryEntry = EntryRequest(seed, seed.Teacher1Id, seed.Cabinet1Id, lessonId: seed.Lesson1Id);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/schedule", theoryEntry)).StatusCode);

        var practiceEntry = EntryRequest(seed, seed.Teacher2Id, seed.Cabinet2Id,
            lessonId: seed.Lesson2Id, subgroupId: subgroup1Id);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/schedule", practiceEntry)).StatusCode);

        var practiceTeacherForWholeGroup = EntryRequest(seed, seed.Teacher2Id, seed.Cabinet1Id,
            lessonId: seed.Lesson1Id, dayOfWeek: 4);
        var wrongWholeGroup = await client.PostAsJsonAsync("api/schedule", practiceTeacherForWholeGroup);
        Assert.Equal(HttpStatusCode.BadRequest, wrongWholeGroup.StatusCode);
        Assert.Contains("не закреплён", await wrongWholeGroup.Content.ReadAsStringAsync());

        var subgroup2TeacherForSubgroup1 = EntryRequest(seed, teacher3Id, seed.Cabinet1Id,
            lessonId: seed.Lesson1Id, subgroupId: subgroup1Id, dayOfWeek: 4);
        var wrongSubgroup = await client.PostAsJsonAsync("api/schedule", subgroup2TeacherForSubgroup1);
        Assert.Equal(HttpStatusCode.BadRequest, wrongSubgroup.StatusCode);
        Assert.Contains("не закреплён", await wrongSubgroup.Content.ReadAsStringAsync());

        var theoryTeacherForSubgroup2 = EntryRequest(seed, seed.Teacher1Id, seed.Cabinet1Id,
            lessonId: seed.Lesson2Id, subgroupId: subgroup2Id, dayOfWeek: 4);
        var wrongTheoryTeacher = await client.PostAsJsonAsync("api/schedule", theoryTeacherForSubgroup2);
        Assert.Equal(HttpStatusCode.BadRequest, wrongTheoryTeacher.StatusCode);
        Assert.Contains("не закреплён", await wrongTheoryTeacher.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ScheduleConflict_WholeGroupTheoryAndSubgroupPractice_Conflict_ParallelSubgroupsAllowed()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacher3Id = await ScheduleTestData.AddTeacherAsync(
            factory, "schedule-teacher-3", "Сидоров", "Сергей", "Петрович");
        var (subgroup1Id, subgroup2Id) =
            await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 80,
            labs: 30, isSubgrouped: true, theory: 20);

        using var client = await MethodistClientAsync(factory);

        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher1Id, curriculumId, seed.Group1Id, "Theory", null);
        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher2Id, curriculumId, seed.Group1Id, "Practice", subgroup1Id);
        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, teacher3Id, curriculumId, seed.Group1Id, "Practice", subgroup2Id);

        var theory = EntryRequest(seed, seed.Teacher1Id, seed.Cabinet1Id, lessonId: seed.Lesson1Id);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/schedule", theory)).StatusCode);

        var subgroup1SameSlot = EntryRequest(seed, seed.Teacher2Id, seed.Cabinet2Id,
            lessonId: seed.Lesson1Id, subgroupId: subgroup1Id);
        var conflictResponse = await client.PostAsJsonAsync("api/schedule", subgroup1SameSlot);
        Assert.Equal(HttpStatusCode.Conflict, conflictResponse.StatusCode);
        var conflictBody = await conflictResponse.Content.ReadFromJsonAsync<ScheduleConflictResponse>();
        Assert.NotNull(conflictBody);
        Assert.Contains(conflictBody!.Conflicts, c => c.Type == "group");

        var subgroup1Parallel = EntryRequest(seed, seed.Teacher2Id, seed.Cabinet1Id,
            lessonId: seed.Lesson2Id, subgroupId: subgroup1Id);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/schedule", subgroup1Parallel)).StatusCode);

        var subgroup2Parallel = EntryRequest(seed, teacher3Id, seed.Cabinet2Id,
            lessonId: seed.Lesson2Id, subgroupId: subgroup2Id);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/schedule", subgroup2Parallel)).StatusCode);

        var schedule = await client.GetFromJsonAsync<GroupScheduleDto>(
            $"api/schedule/group/{seed.Group1Id}?date={ScheduleTestData.WeekDate(3):yyyy-MM-dd}");
        Assert.NotNull(schedule);
        var day = schedule!.Days.Single(d => d.DayOfWeek == 3);
        Assert.Contains(day.Entries, e => e.LessonId == seed.Lesson1Id && e.SubgroupId == null);
        Assert.Contains(day.Entries, e => e.LessonId == seed.Lesson2Id && e.SubgroupId == subgroup1Id);
        Assert.Contains(day.Entries, e => e.LessonId == seed.Lesson2Id && e.SubgroupId == subgroup2Id);
    }

    [Fact]
    public async Task CreateWorkload_SplitsTeachersBySemesterInLookupAndSchedule()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        var teacher3Id = await ScheduleTestData.AddTeacherAsync(
            factory, "schedule-teacher-3", "Сидоров", "Сергей", "Петрович");
        var (subgroup1Id, _) =
            await ScheduleTestData.AddSubgroupsAsync(factory, seed.Group1Id);
        var curriculumId = await ScheduleTestData.AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester: 1, hours: 80,
            labs: 30, isSubgrouped: true, theory: 20);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var item = await db.CurriculumItems
                .Include(i => i.SemesterLoads)
                .SingleAsync(i => i.CurriculumId == curriculumId &&
                                  i.DisciplineId == seed.Discipline1Id);
            item.SemesterLoads.Add(new SemesterLoad
            {
                SemesterNumber = 2,
                Hours = 80
            });
            await db.SaveChangesAsync();
        }

        using var client = await MethodistClientAsync(factory);

        var sem1Theory = await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher2Id, curriculumId, seed.Group1Id,
            "Theory", null, semester: 1, hours: 10);
        Assert.Equal(1, sem1Theory.SemesterNumber);
        Assert.Equal("1 семестр", sem1Theory.SemesterLabel);
        Assert.Equal(10, sem1Theory.TotalQuantityHours);

        var sem2Theory = await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher1Id, curriculumId, seed.Group1Id,
            "Theory", null, semester: 2, hours: 10);
        Assert.Equal(2, sem2Theory.SemesterNumber);
        Assert.Equal("2 семестр", sem2Theory.SemesterLabel);

        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, seed.Teacher2Id, curriculumId, seed.Group1Id,
            "Practice", subgroup1Id, semester: 1, hours: 15);
        await CreateTypedWorkloadAsync(
            client, seed.Discipline1Id, teacher3Id, curriculumId, seed.Group1Id,
            "Practice", subgroup1Id, semester: 2, hours: 15);

        var duplicateSameSemester = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher2Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Theory",
            SemesterNumber = 1,
            TotalQuantityHours = 1
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicateSameSemester.StatusCode);

        var overLimitAcrossSemesters = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher2Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Theory",
            SemesterNumber = 2,
            TotalQuantityHours = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, overLimitAcrossSemesters.StatusCode);
        Assert.Contains("Превышен лимит часов", await overLimitAcrossSemesters.Content.ReadAsStringAsync());

        var invalidSemester = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = seed.Teacher1Id,
            DisciplineId = seed.Discipline1Id,
            CurriculumId = curriculumId,
            GroupId = seed.Group1Id,
            LessonType = "Theory",
            SemesterNumber = 13
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidSemester.StatusCode);
        Assert.Contains("семестр", await invalidSemester.Content.ReadAsStringAsync());

        var theorySem1 = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&lessonType=Theory&semester=1");
        Assert.Equal(new[] { seed.Teacher2Id }, theorySem1!.Select(t => t.Id));

        var theorySem2 = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&lessonType=Theory&semester=2");
        Assert.Equal(new[] { seed.Teacher1Id }, theorySem2!.Select(t => t.Id));

        var theoryAllSemesters = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&lessonType=Theory");
        Assert.Equal(2, theoryAllSemesters!.Count);

        var practiceSem1 = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&subgroupId={subgroup1Id}&lessonType=Practice&semester=1");
        Assert.Equal(new[] { seed.Teacher2Id }, practiceSem1!.Select(t => t.Id));

        var practiceSem2 = await client.GetFromJsonAsync<List<TeacherLookup>>(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&subgroupId={subgroup1Id}&lessonType=Practice&semester=2");
        Assert.Equal(new[] { teacher3Id }, practiceSem2!.Select(t => t.Id));

        var invalidLookup = await client.GetAsync(
            $"api/lookups/teachers?disciplineId={seed.Discipline1Id}&groupId={seed.Group1Id}&lessonType=Theory&semester=13");
        Assert.Equal(HttpStatusCode.BadRequest, invalidLookup.StatusCode);

        var sem1Entry = EntryRequest(seed, seed.Teacher2Id, seed.Cabinet1Id, lessonId: seed.Lesson1Id);
        sem1Entry.SemesterNumber = 1;
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/schedule", sem1Entry)).StatusCode);

        var sem1WrongTeacher = EntryRequest(seed, teacher3Id, seed.Cabinet2Id,
            lessonId: seed.Lesson2Id, dayOfWeek: 4);
        sem1WrongTeacher.SemesterNumber = 1;
        var wrongSem1 = await client.PostAsJsonAsync("api/schedule", sem1WrongTeacher);
        Assert.Equal(HttpStatusCode.BadRequest, wrongSem1.StatusCode);
        Assert.Contains("семестре 1", await wrongSem1.Content.ReadAsStringAsync());

        var sem2Entry = EntryRequest(seed, seed.Teacher1Id, seed.Cabinet2Id,
            lessonId: seed.Lesson2Id, dayOfWeek: 4);
        sem2Entry.SemesterNumber = 2;
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/schedule", sem2Entry)).StatusCode);

        var sem2WrongTeacher = EntryRequest(seed, seed.Teacher2Id, seed.Cabinet1Id,
            lessonId: seed.Lesson1Id, dayOfWeek: 5);
        sem2WrongTeacher.SemesterNumber = 2;
        var wrongSem2 = await client.PostAsJsonAsync("api/schedule", sem2WrongTeacher);
        Assert.Equal(HttpStatusCode.BadRequest, wrongSem2.StatusCode);
        Assert.Contains("семестре 2", await wrongSem2.Content.ReadAsStringAsync());
    }

    private static async Task<WorkloadDto> CreateTypedWorkloadAsync(
        HttpClient client,
        int disciplineId,
        int teacherId,
        int curriculumId,
        int groupId,
        string lessonType,
        int? subgroupId,
        int? semester = null,
        int? hours = null)
    {
        var response = await client.PostAsJsonAsync("api/workloads", new WorkloadRequest
        {
            TeacherId = teacherId,
            DisciplineId = disciplineId,
            CurriculumId = curriculumId,
            GroupId = groupId,
            LessonType = lessonType,
            SubgroupId = subgroupId,
            SemesterNumber = semester,
            TotalQuantityHours = hours
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<WorkloadDto>())!;
    }

    private static ScheduleEntryRequest EntryRequest(
        ScheduleSeed seed,
        int teacherId,
        int cabinetId,
        int lessonId,
        int? subgroupId = null,
        int dayOfWeek = 3) => new()
        {
            Date = ScheduleTestData.WeekDate(dayOfWeek),
            DayOfWeek = dayOfWeek,
            LessonId = lessonId,
            GroupId = seed.Group1Id,
            SubgroupId = subgroupId,
            TeacherId = teacherId,
            CabinetId = cabinetId,
            DisciplineId = seed.Discipline1Id,
            SemesterNumber = 1
        };

    private static async Task<(int GroupId, int SpecializationId)> AddGroupWithOtherSpecializationAsync(
        ApiFactory factory,
        ScheduleSeed seed)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var source = await db.Groups.AsNoTracking().FirstAsync(g => g.Id == seed.Group1Id);
        var specialization = new Specialization
        {
            CodeSpecialization = "09.02.11",
            NameSpecialization = "Сетевое и системное администрирование"
        };
        var group = new Group
        {
            NumberGroup = "100",
            CorpusId = seed.CorpusId,
            CourseId = source.CourseId,
            YearAdmission = source.YearAdmission,
            Specialization = specialization
        };

        db.Groups.Add(group);
        await db.SaveChangesAsync();
        return (group.Id, specialization.Id);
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
