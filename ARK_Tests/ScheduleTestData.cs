using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ARK_Tests;

public sealed record ScheduleSeed(
    int CorpusId,
    int Group1Id,
    int Group2Id,
    int Lesson1Id,
    int Lesson2Id,
    int Cabinet1Id,
    int Cabinet2Id,
    int Discipline1Id,
    int Discipline2Id,
    int Teacher1Id,
    int Teacher2Id,
    int OtherCorpusId,
    int OtherLessonId,
    int SpecializationId,
    int AdmissionYear);

/// <summary>Справочники и звонки, нужные тестам расписания.</summary>
public static class ScheduleTestData
{
    public static async Task<ScheduleSeed> AddAsync(ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var teacherRole = await db.Roles.FirstAsync(r => r.NameRole == "Teacher");

        var corpus = new Corpus { NameCorpus = "Тестовый корпус" };
        var otherCorpus = new Corpus { NameCorpus = "Другой корпус" };
        var course = new Course { NameCourse = "1 курс" };
        var specialization = new Specialization
        {
            CodeSpecialization = "09.02.07",
            NameSpecialization = "Информационные системы и программирование"
        };

        var group1 = new Group
        {
            NumberGroup = "101",
            Corpus = corpus,
            Course = course,
            Specialization = specialization,
            YearAdmission = DateTime.UtcNow
        };
        var group2 = new Group
        {
            NumberGroup = "102",
            Corpus = corpus,
            Course = course,
            Specialization = specialization,
            YearAdmission = DateTime.UtcNow
        };

        var lesson1 = new Lesson
        {
            NumberLesson = "1",
            TimeStart = new TimeOnly(9, 0),
            TimeEnd = new TimeOnly(9, 45),
            Corpus = corpus
        };
        var lesson2 = new Lesson
        {
            NumberLesson = "2",
            TimeStart = new TimeOnly(9, 50),
            TimeEnd = new TimeOnly(10, 35),
            Corpus = corpus
        };
        var otherLesson = new Lesson
        {
            NumberLesson = "1",
            TimeStart = new TimeOnly(8, 0),
            TimeEnd = new TimeOnly(8, 45),
            Corpus = otherCorpus
        };

        var cabinet1 = new Cabinet { NumCab = "101", Corpus = corpus };
        var cabinet2 = new Cabinet { NumCab = "102", Corpus = corpus };

        var discipline1 = new Discipline { NameDiscipline = "Математика" };
        var discipline2 = new Discipline { NameDiscipline = "Информатика" };

        var teacher1 = NewTeacher(teacherRole, "schedule-teacher-1", "Иванова", "Елена", "Александровна");
        var teacher2 = NewTeacher(teacherRole, "schedule-teacher-2", "Петров", "Андрей", "Викторович");

        db.AddRange(
            corpus, otherCorpus, course, specialization,
            group1, group2, lesson1, lesson2, otherLesson,
            cabinet1, cabinet2, discipline1, discipline2,
            teacher1, teacher2);

        await db.SaveChangesAsync();

        return new ScheduleSeed(
            corpus.Id, group1.Id, group2.Id, lesson1.Id, lesson2.Id,
            cabinet1.Id, cabinet2.Id, discipline1.Id, discipline2.Id,
            teacher1.Id, teacher2.Id, otherCorpus.Id, otherLesson.Id,
            specialization.Id, group1.YearAdmission.Year);
    }

    /// <summary>
    /// Создаёт учебный план специальности на год набора и добавляет
    /// дисциплину с часами в указанном семестре.
    /// </summary>
    public static async Task<int> AddCurriculumAsync(
        ApiFactory factory,
        int specializationId,
        int disciplineId,
        int year,
        int semester,
        int hours,
        int labs = 0,
        bool isSubgrouped = false,
        int theory = 0,
        int practice = 0,
        string? code = null,
        bool isExam = false,
        int? curriculumId = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Curriculum curriculum;
        if (curriculumId.HasValue)
        {
            curriculum = await db.Curricula
                .Include(c => c.Items)
                .FirstAsync(c => c.Id == curriculumId.Value);
        }
        else
        {
            curriculum = new Curriculum
            {
                SpecializationId = specializationId,
                Year = year,
                Name = "Тестовый учебный план",
                CreatedAt = DateTime.UtcNow
            };
            db.Curricula.Add(curriculum);
        }

        var item = new CurriculumItem
        {
            DisciplineId = disciplineId,
            Index = curriculum.Items.Count == 0
                ? 1
                : curriculum.Items.Max(i => i.Index) + 1,
            Code = code,
            Theory = theory,
            Labs = labs,
            Practice = practice,
            IsSubgrouped = isSubgrouped
        };
        item.SemesterLoads.Add(new SemesterLoad
        {
            SemesterNumber = semester,
            Hours = hours,
            IsExam = isExam
        });
        curriculum.Items.Add(item);

        await db.SaveChangesAsync();
        return curriculum.Id;
    }

    /// <summary>
    /// Учебный план с практиками УП/ПП/ППД и экзаменом по дисциплине 1 в
    /// выбранном семестре — для проверки размещения особых событий.
    /// </summary>
    public static async Task<int> AddSpecialCurriculumAsync(
        ApiFactory factory,
        ScheduleSeed seed,
        int semester = 1,
        bool includePractices = true,
        int examHours = 2)
    {
        var curriculumId = await AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester, hours: examHours,
            code: "ОУД.01", isExam: true);

        if (!includePractices)
            return curriculumId;

        await AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester, hours: 1,
            code: "УП.01", curriculumId: curriculumId);
        await AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester, hours: 1,
            code: "ПП.01", curriculumId: curriculumId);
        await AddCurriculumAsync(
            factory, seed.SpecializationId, seed.Discipline1Id,
            seed.AdmissionYear, semester, hours: 1,
            code: "ПДП.01", curriculumId: curriculumId);
        return curriculumId;
    }

    public static async Task<int> AddEmptyCurriculumAsync(
        ApiFactory factory,
        int specializationId,
        int year)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var curriculum = new Curriculum
        {
            SpecializationId = specializationId,
            Year = year,
            Name = "Пустой черновик плана",
            CreatedAt = DateTime.UtcNow
        };

        db.Curricula.Add(curriculum);
        await db.SaveChangesAsync();
        return curriculum.Id;
    }

    public static async Task<int> AddEntryAsync(
        ApiFactory factory,
        int dayOfWeek,
        int lessonId,
        int groupId,
        int teacherId,
        int cabinetId,
        int disciplineId,
        int semesterNumber = 1,
        DateOnly? date = null,
        int? subgroupId = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var entryDate = date ?? WeekDate(dayOfWeek);
        var entry = new ScheduleEntry
        {
            Date = entryDate,
            DayOfWeek = ((int)entryDate.DayOfWeek + 6) % 7 + 1,
            LessonId = lessonId,
            GroupId = groupId,
            SubgroupId = subgroupId,
            TeacherId = teacherId,
            CabinetId = cabinetId,
            DisciplineId = disciplineId,
            SemesterNumber = semesterNumber,
            CreatedAt = DateTime.UtcNow
        };

        db.ScheduleEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }

    /// <summary>
    /// Добавляет в корпус недостающие звонки 1–8 и возвращает словарь
    /// «номер урока → id звонка».
    /// </summary>
    public static async Task<Dictionary<int, int>> EnsureEightLessonsAsync(
        ApiFactory factory,
        int corpusId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var lessons = await db.Lessons
            .Where(l => l.CorpusId == corpusId)
            .ToListAsync();

        for (var number = 1; number <= 8; number++)
        {
            if (lessons.Any(l => l.NumberLesson == number.ToString()))
                continue;

            var start = new TimeOnly(8, 0).AddMinutes((number - 1) * 50);
            var lesson = new Lesson
            {
                NumberLesson = number.ToString(),
                TimeStart = start,
                TimeEnd = start.AddMinutes(45),
                CorpusId = corpusId
            };
            lessons.Add(lesson);
            db.Lessons.Add(lesson);
        }

        await db.SaveChangesAsync();

        return lessons.ToDictionary(l => int.Parse(l.NumberLesson), l => l.Id);
    }

    /// <summary>Добавляет преподавателя для тестовых сценариев с несколькими преподавателями.</summary>
    public static async Task<int> AddTeacherAsync(
        ApiFactory factory,
        string login,
        string lastName,
        string firstName = "Иван",
        string patronymic = "Иванович")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var teacherRole = await db.Roles.FirstAsync(r => r.NameRole == "Teacher");
        var teacher = NewTeacher(teacherRole, login, lastName, firstName, patronymic);
        db.Users.Add(teacher);
        await db.SaveChangesAsync();
        return teacher.Id;
    }

    /// <summary>Создаёт для группы две подгруппы (1 и 2) и возвращает их идентификаторы.</summary>
    public static async Task<(int FirstId, int SecondId)> AddSubgroupsAsync(
        ApiFactory factory,
        int groupId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var first = new Subgroup { GroupId = groupId, NumberSubgroup = "1" };
        var second = new Subgroup { GroupId = groupId, NumberSubgroup = "2" };

        db.Subgroups.AddRange(first, second);
        await db.SaveChangesAsync();

        return (first.Id, second.Id);
    }

    /// <summary>
    /// Дата дня недели в тестовой неделе. 2026-12-02 — среда, поэтому
    /// понедельник этой недели — 2026-11-30.
    /// </summary>
    public static DateOnly WeekDate(int dayOfWeek) =>
        new DateOnly(2026, 11, 30).AddDays(dayOfWeek - 1);

    private static User NewTeacher(Role role, string login, string lastName, string firstName, string patronymic) => new()
    {
        Role = role,
        Login = login,
        LastName = lastName,
        FirstName = firstName,
        Patronymic = patronymic,
        Email = $"{login}@example.local",
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(ApiFactory.TestPassword),
        CreatedAt = DateTime.UtcNow
    };
}
