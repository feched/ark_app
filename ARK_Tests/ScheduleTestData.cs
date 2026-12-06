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
    int OtherLessonId);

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
            teacher1.Id, teacher2.Id, otherCorpus.Id, otherLesson.Id);
    }

    public static async Task<int> AddEntryAsync(
        ApiFactory factory,
        int dayOfWeek,
        int lessonId,
        int groupId,
        int teacherId,
        int cabinetId,
        int disciplineId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var entry = new ScheduleEntry
        {
            DayOfWeek = dayOfWeek,
            LessonId = lessonId,
            GroupId = groupId,
            TeacherId = teacherId,
            CabinetId = cabinetId,
            DisciplineId = disciplineId,
            CreatedAt = DateTime.UtcNow
        };

        db.ScheduleEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }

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
