using System.Net;
using System.Net.Http.Json;
using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

public class AdminApiTests
{
    [Fact]
    public async Task Users_Create_WithDuplicateLogin_ReturnsBadRequest()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var roleId = await GetStudentRoleIdAsync(client);
        var payload = new
        {
            Login = "new-student",
            Password = "Passw0rd!",
            LastName = "Иванов",
            FirstName = "Иван",
            Patronymic = "Иванович",
            Email = "new-student@example.local",
            RoleId = roleId
        };

        var first = await client.PostAsJsonAsync("api/users", payload);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var duplicate = await client.PostAsJsonAsync("api/users", payload);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        var json = await ApiTestHelpers.ReadJsonAsync(duplicate);
        Assert.Contains("логин", json.GetProperty("message").GetString()!,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Users_Create_ReturnsUserThatCanLogin()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var roleId = await GetStudentRoleIdAsync(client);
        var response = await client.PostAsJsonAsync("api/users", new
        {
            Login = "created-student",
            Password = "Passw0rd!",
            LastName = "Петрова",
            FirstName = "Анна",
            RoleId = roleId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var newUserClient = ApiTestHelpers.CreateClient(factory);
        var login = await newUserClient.PostAsJsonAsync("api/auth/login", new
        {
            Login = "created-student",
            Password = "Passw0rd!",
            RememberMe = false
        });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Users_Update_ChangesNameAndPassword()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var roleId = await GetStudentRoleIdAsync(client);
        var created = await client.PostAsJsonAsync("api/users", new
        {
            Login = "editable-student",
            Password = "OldPassw0rd!",
            LastName = "Старое",
            FirstName = "Имя",
            RoleId = roleId
        });
        var createdJson = await ApiTestHelpers.ReadJsonAsync(created);
        var userId = createdJson.GetProperty("id").GetInt32();

        var update = await client.PutAsJsonAsync($"api/users/{userId}", new
        {
            Login = "editable-student",
            Password = "NewPassw0rd!",
            LastName = "Новое",
            FirstName = "Имя",
            RoleId = roleId
        });

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var updatedClient = ApiTestHelpers.CreateClient(factory);
        var login = await updatedClient.PostAsJsonAsync("api/auth/login", new
        {
            Login = "editable-student",
            Password = "NewPassw0rd!",
            RememberMe = false
        });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Groups_Delete_RequiresConfirmation_AndCascadesScheduleEntries()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var dependencies = await client.GetFromJsonAsync<DependencyInfoDto>(
            $"api/groups/{seed.Group1Id}/dependencies");
        Assert.NotNull(dependencies);
        Assert.True(dependencies!.Count > 0);

        var blocked = await client.DeleteAsync($"api/groups/{seed.Group1Id}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var deleted = await client.DeleteAsync($"api/groups/{seed.Group1Id}?cascade=true");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Groups.AnyAsync(g => g.Id == seed.Group1Id));
        Assert.False(await db.ScheduleEntries.AnyAsync(e => e.GroupId == seed.Group1Id));
    }

    [Fact]
    public async Task Buildings_Delete_RequiresConfirmation_AndCascadesInfrastructure()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        await ScheduleTestData.AddEntryAsync(
            factory, 3, seed.Lesson1Id, seed.Group1Id, seed.Teacher1Id, seed.Cabinet1Id, seed.Discipline1Id);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var dependencies = await client.GetFromJsonAsync<DependencyInfoDto>(
            $"api/buildings/{seed.CorpusId}/dependencies");
        Assert.NotNull(dependencies);
        Assert.True(dependencies!.Count >= 6);

        var blocked = await client.DeleteAsync($"api/buildings/{seed.CorpusId}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var deleted = await client.DeleteAsync($"api/buildings/{seed.CorpusId}?cascade=true");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Corpus.AnyAsync(c => c.Id == seed.CorpusId));
        Assert.False(await db.Groups.AnyAsync(g => g.CorpusId == seed.CorpusId));
        Assert.False(await db.Cabinets.AnyAsync(c => c.CorpusId == seed.CorpusId));
        Assert.False(await db.Lessons.AnyAsync(l => l.CorpusId == seed.CorpusId));
        Assert.False(await db.ScheduleEntries.AnyAsync());
    }

    [Fact]
    public async Task LessonTimes_Create_AndUpdate_WorkForAdmin()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var ids = await ApiTestHelpers.GetLookupIdsAsync(client);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var created = await client.PostAsJsonAsync("api/lessontimes", new
        {
            CorpusId = ids.CorpusId,
            NumberLesson = "3",
            TimeStart = "11:00",
            TimeEnd = "11:45"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var createdJson = await ApiTestHelpers.ReadJsonAsync(created);
        var lessonId = createdJson.GetProperty("id").GetInt32();

        var update = await client.PutAsJsonAsync($"api/lessontimes/{lessonId}", new
        {
            CorpusId = ids.CorpusId,
            NumberLesson = "3",
            TimeStart = "11:10",
            TimeEnd = "11:55"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var lessons = await client.GetFromJsonAsync<List<LessonTimeRow>>(
            $"api/lessontimes?corpusId={ids.CorpusId}");
        Assert.NotNull(lessons);
        Assert.Contains(lessons!, l => l.Id == lessonId && l.TimeStart == "11:10");
    }

    [Fact]
    public async Task Schedule_Create_IsAllowedForAdmin()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var response = await client.PostAsJsonAsync("api/schedule", new
        {
            Date = "2026-11-30",
            DayOfWeek = 1,
            LessonId = seed.Lesson1Id,
            GroupId = seed.Group1Id,
            TeacherId = seed.Teacher1Id,
            CabinetId = seed.Cabinet1Id,
            DisciplineId = seed.Discipline1Id
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.ScheduleEntries.AnyAsync(e =>
            e.GroupId == seed.Group1Id &&
            e.LessonId == seed.Lesson1Id &&
            e.Date == new DateOnly(2026, 11, 30)));
    }

    [Fact]
    public async Task Specializations_Crud_WorksForAdmin()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var created = await client.PostAsJsonAsync("api/specializations", new
        {
            CodeSpecialization = "23.02.06",
            NameSpecialization = "Организация перевозок и управление на транспорте"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var createdJson = await ApiTestHelpers.ReadJsonAsync(created);
        var specializationId = createdJson.GetProperty("id").GetInt32();

        var list = await client.GetFromJsonAsync<List<SpecializationRow>>("api/specializations");
        Assert.NotNull(list);
        Assert.Contains(list!, s => s.Id == specializationId && s.CodeSpecialization == "23.02.06");

        var update = await client.PutAsJsonAsync($"api/specializations/{specializationId}", new
        {
            CodeSpecialization = "23.02.06",
            NameSpecialization = "Организация перевозок"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var dependencies = await client.GetFromJsonAsync<DependencyInfoDto>(
            $"api/specializations/{specializationId}/dependencies");
        Assert.NotNull(dependencies);
        Assert.Equal(0, dependencies!.Count);

        var deleted = await client.DeleteAsync($"api/specializations/{specializationId}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Subgroups_Crud_WorksForAdmin()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);

        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var created = await client.PostAsJsonAsync("api/subgroups", new
        {
            GroupId = seed.Group1Id,
            NumberSubgroup = "1"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var createdJson = await ApiTestHelpers.ReadJsonAsync(created);
        var subgroupId = createdJson.GetProperty("id").GetInt32();

        var list = await client.GetFromJsonAsync<List<SubgroupRow>>(
            $"api/subgroups?groupId={seed.Group1Id}");
        Assert.NotNull(list);
        Assert.Contains(list!, s =>
            s.Id == subgroupId &&
            s.GroupId == seed.Group1Id &&
            s.NumberSubgroup == "1");

        var update = await client.PutAsJsonAsync($"api/subgroups/{subgroupId}", new
        {
            GroupId = seed.Group1Id,
            NumberSubgroup = "2"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var deleted = await client.DeleteAsync($"api/subgroups/{subgroupId}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Subgroups.AnyAsync(s => s.Id == subgroupId));
    }

    [Fact]
    public async Task Curricula_Create_AddItem_AndCascadeDelete()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var ids = await ApiTestHelpers.GetLookupIdsAsync(client);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var disciplines = await client.GetFromJsonAsync<List<DisciplineRow>>("api/disciplines");
        Assert.NotNull(disciplines);
        var disciplineId = disciplines!.Single().Id;

        var created = await client.PostAsJsonAsync("api/curricula", new
        {
            SpecializationId = ids.SpecializationId,
            Year = 2026,
            Name = "Базовый план"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var createdJson = await ApiTestHelpers.ReadJsonAsync(created);
        var curriculumId = createdJson.GetProperty("id").GetInt32();

        var item = await client.PostAsJsonAsync($"api/curricula/{curriculumId}/items", new
        {
            Index = 1,
            DisciplineId = disciplineId,
            SemesterLoads = new[]
            {
                new { SemesterNumber = 1, Hours = 100 },
                new { SemesterNumber = 2, Hours = 80 }
            }
        });
        Assert.Equal(HttpStatusCode.Created, item.StatusCode);

        var itemId = (await ApiTestHelpers.ReadJsonAsync(item)).GetProperty("id").GetInt32();

        var updated = await client.PutAsJsonAsync($"api/curricula/items/{itemId}", new
        {
            Index = 1,
            DisciplineId = disciplineId,
            SemesterLoads = new[]
            {
                new { SemesterNumber = 1, Hours = 90 },
                new { SemesterNumber = 3, Hours = 30 }
            }
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var detail = await client.GetFromJsonAsync<CurriculumDetailDto>($"api/curricula/{curriculumId}");
        Assert.NotNull(detail);
        Assert.Equal(120, detail!.TotalHours);
        var detailItem = Assert.Single(detail.Items);
        Assert.Equal(2, detailItem.SemesterLoads.Count);
        Assert.Contains(detailItem.SemesterLoads, load => load.SemesterNumber == 3 && load.Hours == 30);

        var dependencies = await client.GetFromJsonAsync<DependencyInfoDto>(
            $"api/curricula/{curriculumId}/dependencies");
        Assert.NotNull(dependencies);
        Assert.Equal(3, dependencies!.Count); // 1 строка + 2 семестровые нагрузки

        var blocked = await client.DeleteAsync($"api/curricula/{curriculumId}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var deleted = await client.DeleteAsync($"api/curricula/{curriculumId}?cascade=true");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var missing = await client.GetAsync($"api/curricula/{curriculumId}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Curricula_AddItem_RejectsDuplicateDiscipline()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var ids = await ApiTestHelpers.GetLookupIdsAsync(client);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var disciplines = await client.GetFromJsonAsync<List<DisciplineRow>>("api/disciplines");
        var disciplineId = disciplines!.Single().Id;

        var created = await client.PostAsJsonAsync("api/curricula", new
        {
            SpecializationId = ids.SpecializationId,
            Year = 2026
        });
        var curriculumId = (await ApiTestHelpers.ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var payload = new
        {
            Index = 1,
            DisciplineId = disciplineId,
            SemesterLoads = Array.Empty<object>()
        };

        Assert.Equal(
            HttpStatusCode.Created,
            (await client.PostAsJsonAsync($"api/curricula/{curriculumId}/items", payload)).StatusCode);

        var duplicate = await client.PostAsJsonAsync($"api/curricula/{curriculumId}/items", new
        {
            Index = 2,
            DisciplineId = disciplineId,
            SemesterLoads = Array.Empty<object>()
        });

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }

    [Fact]
    public async Task Curricula_Item_PersistsIsSubgroupedFlag()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var ids = await ApiTestHelpers.GetLookupIdsAsync(client);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var disciplines = await client.GetFromJsonAsync<List<DisciplineRow>>("api/disciplines");
        var disciplineId = disciplines!.Single().Id;

        var createdCurriculum = await client.PostAsJsonAsync("api/curricula", new
        {
            SpecializationId = ids.SpecializationId,
            Year = 2026
        });
        var curriculumId = (await ApiTestHelpers.ReadJsonAsync(createdCurriculum))
            .GetProperty("id").GetInt32();

        var createRequest = new CurriculumItemRequest
        {
            Index = 1,
            DisciplineId = disciplineId,
            IsSubgrouped = true,
            Labs = 30,
            SemesterLoads = new List<SemesterLoadRequest>
            {
                new() { SemesterNumber = 1, Hours = 30 }
            }
        };

        var created = await client.PostAsJsonAsync(
            $"api/curricula/{curriculumId}/items", createRequest);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var createdJson = await ApiTestHelpers.ReadJsonAsync(created);
        Assert.True(createdJson.GetProperty("isSubgrouped").GetBoolean());
        var itemId = createdJson.GetProperty("id").GetInt32();

        var detail = await client.GetFromJsonAsync<CurriculumDetailDto>(
            $"api/curricula/{curriculumId}");
        var item = Assert.Single(detail!.Items);
        Assert.True(item.IsSubgrouped);
        Assert.Equal(30, item.Labs);

        createRequest.IsSubgrouped = false;
        var updated = await client.PutAsJsonAsync(
            $"api/curricula/items/{itemId}", createRequest);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var detailAfterUpdate = await client.GetFromJsonAsync<CurriculumDetailDto>(
            $"api/curricula/{curriculumId}");
        var updatedItem = Assert.Single(detailAfterUpdate!.Items);
        Assert.False(updatedItem.IsSubgrouped);
        Assert.Equal(30, updatedItem.Labs);
    }

    [Fact]
    public async Task Users_Delete_AnotherAdmin_IsRejected()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var roles = await client.GetFromJsonAsync<List<RoleDto>>("api/users/roles");
        var adminRoleId = roles!.Single(role => role.NameRole == "Admin").Id;

        var created = await client.PostAsJsonAsync("api/users", new
        {
            Login = "second-admin",
            Password = "Passw0rd!",
            LastName = "Админов",
            FirstName = "Пётр",
            RoleId = adminRoleId
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdId = (await ApiTestHelpers.ReadJsonAsync(created)).GetProperty("id").GetInt32();

        var response = await client.DeleteAsync($"api/users/{createdId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = await ApiTestHelpers.ReadJsonAsync(response);
        Assert.Contains("администратора", json.GetProperty("message").GetString()!);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Users.AnyAsync(u => u.Id == createdId));
    }

    [Fact]
    public async Task Users_Delete_CurrentUser_IsRejected()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        int adminId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            adminId = await db.Users
                .Where(u => u.Login == "admin")
                .Select(u => u.Id)
                .SingleAsync();
        }

        var response = await client.DeleteAsync($"api/users/{adminId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = await ApiTestHelpers.ReadJsonAsync(response);
        Assert.Contains("администратора", json.GetProperty("message").GetString()!);
    }

    [Fact]
    public async Task Disciplines_Create_NormalizesName_AndRejectsDuplicate()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var first = await client.PostAsJsonAsync("api/disciplines", new
        {
            NameDiscipline = "Русский язык"
        });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var duplicate = await client.PostAsJsonAsync("api/disciplines", new
        {
            NameDiscipline = "  русский язык  "
        });

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var names = await db.Disciplines
            .Where(d => d.NameDiscipline.Trim().ToLower() == "русский язык")
            .ToListAsync();
        Assert.Single(names);
        Assert.Equal("Русский язык", names[0].NameDiscipline);
    }

    [Fact]
    public async Task Groups_Create_NormalizesNumber_AndRejectsDuplicate()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var lookups = await ApiTestHelpers.GetLookupIdsAsync(client);
        var payload = new
        {
            NumberGroup = "105",
            CorpusId = seed.CorpusId,
            SpecializationId = seed.SpecializationId,
            CourseId = lookups.CourseId
        };

        var first = await client.PostAsJsonAsync("api/groups", payload);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var duplicate = await client.PostAsJsonAsync("api/groups", new
        {
            NumberGroup = " 105 ",
            CorpusId = seed.CorpusId,
            SpecializationId = seed.SpecializationId,
            CourseId = lookups.CourseId
        });

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Single(await db.Groups
            .Where(g => g.NumberGroup.Trim().ToLower() == "105")
            .ToListAsync());
    }

    [Fact]
    public async Task Cabinets_Create_NormalizesNumber_AndRejectsDuplicate()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var first = await client.PostAsJsonAsync("api/cabinets", new
        {
            NumCab = "305",
            CorpusId = seed.CorpusId
        });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var duplicate = await client.PostAsJsonAsync("api/cabinets", new
        {
            NumCab = " 305 ",
            CorpusId = seed.CorpusId
        });

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Single(await db.Cabinets
            .Where(c => c.NumCab.Trim().ToLower() == "305")
            .ToListAsync());
    }

    [Fact]
    public async Task Cabinets_AllowDashInNumber_OnCreateAndUpdate()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        var seed = await ScheduleTestData.AddAsync(factory);
        using var client = ApiTestHelpers.CreateClient(factory);

        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        var created = await client.PostAsJsonAsync("api/cabinets", new
        {
            NumCab = "2-4",
            CorpusId = seed.CorpusId
        });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);

        var cabinet = await created.Content.ReadFromJsonAsync<CabinetResponse>();
        Assert.NotNull(cabinet);

        var updated = await client.PutAsJsonAsync($"api/cabinets/{cabinet!.Id}", new
        {
            NumCab = "2-4а",
            CorpusId = seed.CorpusId
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Cabinets.AnyAsync(c => c.Id == cabinet.Id && c.NumCab == "2-4а"));
    }

    private sealed class CabinetResponse
    {
        public int Id { get; set; }
        public string NumCab { get; set; } = string.Empty;
    }

    [Fact]
    public async Task Disciplines_GetAll_ReportsCurriculumUsage_AndDeleteIsBlocked()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        int disciplineId;
        int curriculumId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var specialization = await db.Specializations.FirstAsync();
            var discipline = await db.Disciplines.FirstAsync();

            var curriculum = new Curriculum
            {
                SpecializationId = specialization.Id,
                Year = 2026
            };
            db.Curricula.Add(curriculum);
            await db.SaveChangesAsync();

            db.CurriculumItems.Add(new CurriculumItem
            {
                CurriculumId = curriculum.Id,
                DisciplineId = discipline.Id,
                Index = 1
            });
            await db.SaveChangesAsync();

            disciplineId = discipline.Id;
            curriculumId = curriculum.Id;
        }

        var disciplines = await client.GetFromJsonAsync<List<DisciplineRow>>("api/disciplines");
        Assert.NotNull(disciplines);
        var linked = Assert.Single(disciplines!, d => d.Id == disciplineId);
        Assert.Equal(1, linked.CurriculumCount);

        // Даже с cascade=true дисциплину из учебного плана удалять нельзя.
        var response = await client.DeleteAsync($"api/disciplines/{disciplineId}?cascade=true");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var json = await ApiTestHelpers.ReadJsonAsync(response);
        Assert.Contains("учебному плану", json.GetProperty("message").GetString()!);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.True(await db.Disciplines.AnyAsync(d => d.Id == disciplineId));
            Assert.True(await db.CurriculumItems.AnyAsync(i => i.CurriculumId == curriculumId));
        }
    }

    [Fact]
    public async Task Specializations_Delete_CascadesCurriculaItemsAndLoads()
    {
        using var factory = await ApiTestHelpers.CreateSeededFactoryAsync();
        using var client = ApiTestHelpers.CreateClient(factory);
        var auth = await ApiTestHelpers.LoginAsync(client, "admin");
        client.WithBearer(auth.AccessToken);

        int specializationId;
        int curriculumId;
        int itemId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var specialization = new Specialization
            {
                CodeSpecialization = "07.02.01",
                NameSpecialization = "Архитектура"
            };
            var discipline = await db.Disciplines.FirstAsync();

            db.Specializations.Add(specialization);
            await db.SaveChangesAsync();

            var curriculum = new Curriculum
            {
                SpecializationId = specialization.Id,
                Year = 2026
            };
            db.Curricula.Add(curriculum);
            await db.SaveChangesAsync();

            var item = new CurriculumItem
            {
                CurriculumId = curriculum.Id,
                DisciplineId = discipline.Id,
                Index = 1,
                TotalLoad = 108
            };
            db.CurriculumItems.Add(item);
            await db.SaveChangesAsync();

            db.SemesterLoads.Add(new SemesterLoad
            {
                CurriculumItemId = item.Id,
                SemesterNumber = 1,
                Hours = 108
            });
            await db.SaveChangesAsync();

            specializationId = specialization.Id;
            curriculumId = curriculum.Id;
            itemId = item.Id;
        }

        var response = await client.DeleteAsync($"api/specializations/{specializationId}?cascade=true");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Specializations.AnyAsync(s => s.Id == specializationId));
            Assert.False(await db.Curricula.AnyAsync(c => c.Id == curriculumId));
            Assert.False(await db.CurriculumItems.AnyAsync(i => i.Id == itemId));
            Assert.False(await db.SemesterLoads.AnyAsync(l => l.CurriculumItemId == itemId));
        }
    }

    private static async Task<int> GetStudentRoleIdAsync(HttpClient client)
    {
        var roles = await client.GetFromJsonAsync<List<RoleDto>>("api/users/roles");
        Assert.NotNull(roles);
        return roles!.Single(role => role.NameRole == "Student").Id;
    }

    private sealed class LessonTimeRow
    {
        public int Id { get; set; }
        public string TimeStart { get; set; } = string.Empty;
    }

    private sealed class DisciplineRow
    {
        public int Id { get; set; }
        public string NameDiscipline { get; set; } = string.Empty;
        public int CurriculumCount { get; set; }
    }

    private sealed class SpecializationRow
    {
        public int Id { get; set; }
        public string CodeSpecialization { get; set; } = string.Empty;
        public string NameSpecialization { get; set; } = string.Empty;
    }

    private sealed class SubgroupRow
    {
        public int Id { get; set; }
        public int GroupId { get; set; }
        public string NumberSubgroup { get; set; } = string.Empty;
    }
}
