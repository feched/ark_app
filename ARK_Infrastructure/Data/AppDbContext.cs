using System;
using System.Collections.Generic;
using System.Data;
using System.Text;
using ARK_Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ARK_Infrastructure.Data
{

    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<Role> Roles => Set<Role>();
        public DbSet<User> Users => Set<User>();
        public DbSet<UserSession> UserSessions => Set<UserSession>();
        public DbSet<Group> Groups => Set<Group>();
        public DbSet<Subgroup> Subgroups => Set<Subgroup>();
        public DbSet<Corpus> Corpus => Set<Corpus>();
        public DbSet<Course> Courses => Set<Course>();
        public DbSet<Specialization> Specializations => Set<Specialization>();
        public DbSet<Discipline> Disciplines => Set<Discipline>();
        public DbSet<Cabinet> Cabinets => Set<Cabinet>();
        public DbSet<TypeCabinet> TypeCabinets => Set<TypeCabinet>();
        public DbSet<Lesson> Lessons => Set<Lesson>();
        public DbSet<ScheduleEntry> ScheduleEntries => Set<ScheduleEntry>();
        public DbSet<ScheduleSpecialEntry> ScheduleSpecialEntries => Set<ScheduleSpecialEntry>();
        public DbSet<ScheduleSpecialAssistant> ScheduleSpecialAssistants => Set<ScheduleSpecialAssistant>();
        public DbSet<Curriculum> Curricula => Set<Curriculum>();
        public DbSet<CurriculumItem> CurriculumItems => Set<CurriculumItem>();
        public DbSet<Note> Notes => Set<Note>();
        public DbSet<SemesterLoad> SemesterLoads => Set<SemesterLoad>();
        public DbSet<Workload> Workloads => Set<Workload>();
        public DbSet<TeacherSpecialization> TeacherSpecializations => Set<TeacherSpecialization>();
        public DbSet<ClassTeacher> ClassTeachers => Set<ClassTeacher>();



        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // В базе используются колонки timestamp without time zone, а в коде — UTC DateTime.
            // Конвертер убирает Kind при записи и возвращает UTC при чтении.
            var utcDateTime = new ValueConverter<DateTime, DateTime>(
                v => DateTime.SpecifyKind(v.ToUniversalTime(), DateTimeKind.Unspecified),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            var utcNullableDateTime = new ValueConverter<DateTime?, DateTime?>(
                v => v.HasValue
                    ? DateTime.SpecifyKind(v.Value.ToUniversalTime(), DateTimeKind.Unspecified)
                    : v,
                v => v.HasValue
                    ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)
                    : v);

            // Маппинг таблицы roles
            modelBuilder.Entity<Role>(entity =>
            {
                entity.ToTable("roles");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_role");
                entity.Property(e => e.NameRole).HasColumnName("name_role");
                entity.Property(e => e.Alias).HasColumnName("alias").HasMaxLength(100);
                entity.Property(e => e.Description).HasColumnName("description");
            });

            // Маппинг таблицы users
            modelBuilder.Entity<User>(entity =>
            {
                entity.ToTable("users");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_users");
                entity.Property(e => e.RoleId).HasColumnName("id_role");
                entity.Property(e => e.LastName).HasColumnName("last_name");
                entity.Property(e => e.FirstName).HasColumnName("first_name");
                entity.Property(e => e.Patronymic).HasColumnName("patronymic");
                entity.Property(e => e.Email).HasColumnName("email");
                entity.Property(e => e.Login).HasColumnName("login").IsRequired();
                entity.Property(e => e.PasswordHash).HasColumnName("pass_hash");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");

                entity.HasOne(d => d.Role)
                      .WithMany(p => p.Users)
                      .HasForeignKey(d => d.RoleId);
            });

            // Маппинг таблицы user_session (refresh-токены).
            // Таблица уже присутствует в исходной схеме БД, поэтому переиспользуем её.
            modelBuilder.Entity<UserSession>(entity =>
            {
                entity.ToTable("user_session");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_session");
                entity.Property(e => e.UserId).HasColumnName("user_id");
                entity.Property(e => e.TokenHash)
                      .HasColumnName("refresh_token_hash")
                      .HasMaxLength(256)
                      .IsRequired();
                entity.Property(e => e.ExpiryDate)
                      .HasColumnName("expires_at")
                      .HasColumnType("timestamp without time zone")
                      .HasConversion(utcDateTime);
                entity.Property(e => e.IsRevoked)
                      .HasColumnName("revoked")
                      .HasDefaultValue(false);
                entity.Property(e => e.RememberMe)
                      .HasColumnName("remember_me")
                      .HasDefaultValue(false);
                entity.Property(e => e.CreatedAt)
                      .HasColumnName("created_at")
                      .HasColumnType("timestamp without time zone")
                      .HasDefaultValueSql("now()")
                      .HasConversion(utcDateTime);
                entity.Property(e => e.RevokedAt)
                      .HasColumnName("revoked_at")
                      .HasColumnType("timestamp without time zone")
                      .HasConversion(utcNullableDateTime);
                entity.Property(e => e.ReplacedByTokenHash)
                      .HasColumnName("replaced_by_token_hash");

                entity.HasIndex(e => e.TokenHash).IsUnique();
                entity.HasIndex(e => e.UserId);

                entity.HasOne(d => d.User)
                      .WithMany(p => p.Sessions)
                      .HasForeignKey(d => d.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // Маппинг таблицы group_
            modelBuilder.Entity<Group>(entity =>
            {
                entity.ToTable("group_");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_group");
                entity.Property(e => e.NumberGroup).HasColumnName("number_group");
                entity.Property(e => e.CorpusId).HasColumnName("corpus");
                entity.Property(e => e.SpecializationId).HasColumnName("specialization");
                entity.Property(e => e.CourseId).HasColumnName("course");
                entity.Property(e => e.YearAdmission).HasColumnName("year_admission");

                entity.HasOne(d => d.Corpus).WithMany().HasForeignKey(d => d.CorpusId);
                entity.HasOne(d => d.Specialization).WithMany().HasForeignKey(d => d.SpecializationId);
                entity.HasOne(d => d.Course).WithMany().HasForeignKey(d => d.CourseId);
            });

            // Маппинг таблицы subgroup (подгруппы внутри группы).
            modelBuilder.Entity<Subgroup>(entity =>
            {
                entity.ToTable("subgroup");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_subgroup");
                entity.Property(e => e.GroupId).HasColumnName("group_");
                entity.Property(e => e.NumberSubgroup)
                      .HasColumnName("num_subgroup")
                      .HasMaxLength(256);

                entity.HasOne(e => e.Group)
                      .WithMany()
                      .HasForeignKey(e => e.GroupId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.GroupId, e.NumberSubgroup })
                      .IsUnique()
                      .HasDatabaseName("ux_subgroup_group_number");
            });

            // Маппинг таблицы corpus
            modelBuilder.Entity<Corpus>(entity => {
                entity.ToTable("corpus");
                entity.Property(e => e.Id).HasColumnName("id_corpus");
                entity.Property(e => e.NameCorpus).HasColumnName("name_corpus");
                entity.Property(e => e.Description).HasColumnName("description");
            });

            // Маппинг таблицы type_cabinet
            modelBuilder.Entity<TypeCabinet>(entity => {
                entity.ToTable("type_cabinet");
                entity.Property(e => e.Id).HasColumnName("id_type_cabinet");
                entity.Property(e => e.NameTypeCabinet).HasColumnName("name_type_cabinet");
            });

            // Маппинг таблицы course
            modelBuilder.Entity<Course>(entity => {
                entity.ToTable("course");
                entity.Property(e => e.Id).HasColumnName("id_course");
                entity.Property(e => e.NameCourse).HasColumnName("name_course");
            });

            // Маппинг таблицы specialization
            modelBuilder.Entity<Specialization>(entity => {
                entity.ToTable("specialization");
                entity.Property(e => e.Id).HasColumnName("id_specialization");
                entity.Property(e => e.CodeSpecialization).HasColumnName("code_specialization");
                entity.Property(e => e.NameSpecialization).HasColumnName("name_specialization");
            });

            // Маппинг таблицы discipline
            modelBuilder.Entity<Discipline>(entity =>
            {
                entity.ToTable("discipline");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_discipline");
                entity.Property(e => e.NameDiscipline).HasColumnName("name_discipline");
                entity.Property(e => e.IsRv)
                      .HasColumnName("is_rv")
                      .HasDefaultValue(false);
            });

            // Маппинг таблицы cabinet
            modelBuilder.Entity<Cabinet>(entity =>
            {
                entity.ToTable("cabinet");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_cabinet");
                entity.Property(e => e.NumCab).HasColumnName("num_cab");
                entity.Property(e => e.CorpusId).HasColumnName("corpus");
                entity.Property(e => e.TypeCabinetId).HasColumnName("type_cabinet");

                // Настройка связей
                entity.HasOne(d => d.Corpus)
                      .WithMany()
                      .HasForeignKey(d => d.CorpusId);

                entity.HasOne(d => d.TypeCabinet)
                      .WithMany()
                      .HasForeignKey(d => d.TypeCabinetId);
            });

            // Звонки (время уроков) привязаны к корпусу.
            modelBuilder.Entity<Lesson>(entity =>
            {
                entity.ToTable("lessons");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_lessons");
                entity.Property(e => e.NumberLesson)
                      .HasColumnName("number_lessons")
                      .HasMaxLength(12)
                      .IsRequired();
                entity.Property(e => e.TimeStart)
                      .HasColumnName("time_start")
                      .HasColumnType("time without time zone");
                entity.Property(e => e.TimeEnd)
                      .HasColumnName("time_end")
                      .HasColumnType("time without time zone");
                entity.Property(e => e.CorpusId).HasColumnName("corpus").IsRequired();

                entity.HasOne(e => e.Corpus)
                      .WithMany()
                      .HasForeignKey(e => e.CorpusId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.CorpusId)
                      .HasDatabaseName("idx_lessons_corpus");
                entity.HasIndex(e => new { e.CorpusId, e.NumberLesson })
                      .IsUnique()
                      .HasDatabaseName("ux_lessons_corpus_number");
            });

            // Расписание на конкретную календарную дату.
            modelBuilder.Entity<ScheduleEntry>(entity =>
            {
                entity.ToTable("schedule_entry");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_entry");
                entity.Property(e => e.Date)
                      .HasColumnName("date_")
                      .HasColumnType("date")
                      .IsRequired();
                entity.Property(e => e.DayOfWeek).HasColumnName("day_of_week").IsRequired();
                entity.Property(e => e.LessonId).HasColumnName("lesson").IsRequired();
                entity.Property(e => e.GroupId).HasColumnName("group_").IsRequired();
                entity.Property(e => e.SubgroupId).HasColumnName("subgroup");
                entity.Property(e => e.TeacherId).HasColumnName("teacher").IsRequired();
                // M18: заменяющий преподаватель (null — урок ведёт основной).
                entity.Property(e => e.ReplacementTeacherId).HasColumnName("replacement_teacher");
                entity.Property(e => e.CabinetId).HasColumnName("cabinet").IsRequired();
                entity.Property(e => e.DisciplineId).HasColumnName("discipline").IsRequired();
                entity.Property(e => e.SemesterNumber)
                      .HasColumnName("semester_number")
                      .IsRequired()
                      .HasDefaultValue(1);
                entity.Property(e => e.CreatedAt)
                      .HasColumnName("created_at")
                      .HasColumnType("timestamp without time zone")
                      .HasDefaultValueSql("now()")
                      .HasConversion(utcDateTime);
                entity.Property(e => e.UpdatedAt)
                      .HasColumnName("updated_at")
                      .HasColumnType("timestamp without time zone")
                      .HasConversion(utcNullableDateTime);

                entity.HasOne(e => e.Lesson)
                      .WithMany()
                      .HasForeignKey(e => e.LessonId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Group)
                      .WithMany()
                      .HasForeignKey(e => e.GroupId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Subgroup)
                      .WithMany()
                      .HasForeignKey(e => e.SubgroupId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Teacher)
                      .WithMany()
                      .HasForeignKey(e => e.TeacherId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.ReplacementTeacher)
                      .WithMany()
                      .HasForeignKey(e => e.ReplacementTeacherId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Cabinet)
                      .WithMany()
                      .HasForeignKey(e => e.CabinetId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Discipline)
                      .WithMany()
                      .HasForeignKey(e => e.DisciplineId)
                      .OnDelete(DeleteBehavior.Restrict);

                // В одном слоте у группы может быть один урок для всей группы
                // или по одному уроку на каждую подгруппу. Уникальность с
                // подгруппой в ключе разрешает параллельные занятия подгрупп.
                entity.HasIndex(e => new
                      {
                          e.Date,
                          e.LessonId,
                          e.GroupId,
                          e.SubgroupId,
                          e.SemesterNumber
                      })
                      .IsUnique()
                      .HasDatabaseName("ux_schedule_entry_group_slot");
                // Индексы для быстрой проверки накладок преподавателя и кабинета.
                entity.HasIndex(e => new { e.Date, e.LessonId, e.TeacherId })
                      .HasDatabaseName("idx_schedule_entry_teacher_slot");
                entity.HasIndex(e => new { e.Date, e.LessonId, e.CabinetId })
                      .HasDatabaseName("idx_schedule_entry_cabinet_slot");
                // Быстрый подсчёт занятых часов по дисциплине и семестру.
                entity.HasIndex(e => new { e.GroupId, e.DisciplineId, e.SemesterNumber })
                      .HasDatabaseName("idx_schedule_entry_group_discipline_semester");
            });

            // Особые события расписания (M16): буквы практики и экзамена.
            modelBuilder.Entity<ScheduleSpecialEntry>(entity =>
            {
                entity.ToTable("schedule_special_entry");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_special_entry");
                entity.Property(e => e.Date)
                      .HasColumnName("date_")
                      .HasColumnType("date")
                      .IsRequired();
                entity.Property(e => e.DayOfWeek).HasColumnName("day_of_week").IsRequired();
                entity.Property(e => e.LessonId).HasColumnName("lesson").IsRequired();
                entity.Property(e => e.GroupId).HasColumnName("group_").IsRequired();
                entity.Property(e => e.Kind)
                      .HasColumnName("kind")
                      .HasMaxLength(16)
                      .IsRequired();
                entity.Property(e => e.PracticeType)
                      .HasColumnName("practice_type")
                      .HasMaxLength(8);
                entity.Property(e => e.CabinetId).HasColumnName("cabinet");
                // M18: дисциплина и преподаватель экзамена.
                entity.Property(e => e.DisciplineId).HasColumnName("discipline");
                entity.Property(e => e.TeacherId).HasColumnName("teacher");
                entity.Property(e => e.SemesterNumber)
                      .HasColumnName("semester_number")
                      .IsRequired()
                      .HasDefaultValue(1);
                entity.Property(e => e.CreatedAt)
                      .HasColumnName("created_at")
                      .HasColumnType("timestamp without time zone")
                      .HasDefaultValueSql("now()")
                      .HasConversion(utcDateTime);

                entity.HasOne(e => e.Lesson)
                      .WithMany()
                      .HasForeignKey(e => e.LessonId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Group)
                      .WithMany()
                      .HasForeignKey(e => e.GroupId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Cabinet)
                      .WithMany()
                      .HasForeignKey(e => e.CabinetId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Discipline)
                      .WithMany()
                      .HasForeignKey(e => e.DisciplineId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Teacher)
                      .WithMany()
                      .HasForeignKey(e => e.TeacherId)
                      .OnDelete(DeleteBehavior.Restrict);

                // Один особый урок на слот группы (независимо от семестра).
                entity.HasIndex(e => new { e.Date, e.LessonId, e.GroupId })
                      .IsUnique()
                      .HasDatabaseName("ux_schedule_special_group_slot");
                // Быстрая проверка занятости аудитории экзаменом.
                entity.HasIndex(e => new { e.Date, e.LessonId, e.CabinetId })
                      .HasDatabaseName("idx_schedule_special_cabinet_slot");
                // Поиск экзаменов преподавателя за день (M18).
                entity.HasIndex(e => new { e.Date, e.TeacherId })
                      .HasDatabaseName("idx_schedule_special_teacher_date");
            });

            // Ассистенты преподавателя на экзамене (M18).
            modelBuilder.Entity<ScheduleSpecialAssistant>(entity =>
            {
                entity.ToTable("schedule_special_assistant");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_special_assistant");
                entity.Property(e => e.SpecialEntryId).HasColumnName("special_entry").IsRequired();
                entity.Property(e => e.TeacherId).HasColumnName("teacher").IsRequired();

                entity.HasOne(e => e.SpecialEntry)
                      .WithMany(s => s.Assistants)
                      .HasForeignKey(e => e.SpecialEntryId)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Teacher)
                      .WithMany()
                      .HasForeignKey(e => e.TeacherId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.SpecialEntryId, e.TeacherId })
                      .IsUnique()
                      .HasDatabaseName("ux_schedule_special_assistant_entry_teacher");
                entity.HasIndex(e => e.TeacherId)
                      .HasDatabaseName("idx_schedule_special_assistant_teacher");
            });

            // Учебный план: заголовок специальности и года набора.
            modelBuilder.Entity<Curriculum>(entity =>
            {
                entity.ToTable("curriculum");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_curriculum");
                entity.Property(e => e.SpecializationId).HasColumnName("specialization");
                entity.Property(e => e.Year).HasColumnName("year").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(256);
                entity.Property(e => e.TotalLoad).HasColumnName("total_load");
                entity.Property(e => e.CreatedAt)
                      .HasColumnName("created_at")
                      .HasColumnType("timestamp without time zone")
                      .HasDefaultValueSql("now()")
                      .HasConversion(utcDateTime);

                entity.HasOne(e => e.Specialization)
                      .WithMany()
                      .HasForeignKey(e => e.SpecializationId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.SpecializationId, e.Year })
                      .HasDatabaseName("idx_curriculum_specialization_year");
            });

            // Строка плана: дисциплина с порядковым номером.
            modelBuilder.Entity<CurriculumItem>(entity =>
            {
                entity.ToTable("curriculum_item");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_curriculum_item");
                entity.Property(e => e.CurriculumId).HasColumnName("curriculum");
                entity.Property(e => e.DisciplineId).HasColumnName("discipline");
                entity.Property(e => e.Index).HasColumnName("idx");
                entity.Property(e => e.Code)
                      .HasColumnName("code")
                      .HasMaxLength(32);
                entity.Property(e => e.IsSubgrouped)
                      .HasColumnName("is_subgrouped")
                      .HasDefaultValue(false);
                entity.Property(e => e.TotalLoad).HasColumnName("total_load");
                entity.Property(e => e.IndependentWork).HasColumnName("independent_work");
                entity.Property(e => e.TotalClasses).HasColumnName("total_classes");
                entity.Property(e => e.Theory).HasColumnName("theory");
                entity.Property(e => e.Labs).HasColumnName("labs");
                entity.Property(e => e.Coursework).HasColumnName("coursework");
                entity.Property(e => e.Practice).HasColumnName("practice");
                entity.Property(e => e.Consultations).HasColumnName("consultations");
                entity.Property(e => e.Attestation).HasColumnName("attestation");

                entity.HasOne(e => e.Curriculum)
                      .WithMany(c => c.Items)
                      .HasForeignKey(e => e.CurriculumId)
                      .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Discipline)
                      .WithMany()
                      .HasForeignKey(e => e.DisciplineId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.CurriculumId, e.Index })
                      .IsUnique()
                      .HasDatabaseName("ux_curriculum_item_index");
            });

            // Часы дисциплины по семестрам.
            modelBuilder.Entity<SemesterLoad>(entity =>
            {
                entity.ToTable("curriculum_semester_load");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_semester_load");
                entity.Property(e => e.CurriculumItemId).HasColumnName("curriculum_item");
                entity.Property(e => e.SemesterNumber).HasColumnName("semester_number");
                entity.Property(e => e.Hours).HasColumnName("hours");
                entity.Property(e => e.IsExam).HasColumnName("is_exam").HasDefaultValue(false);
                entity.Property(e => e.IsTest).HasColumnName("is_test").HasDefaultValue(false);
                entity.Property(e => e.IsDiffTest).HasColumnName("is_diff_test").HasDefaultValue(false);

                entity.HasOne(e => e.CurriculumItem)
                      .WithMany(i => i.SemesterLoads)
                      .HasForeignKey(e => e.CurriculumItemId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.CurriculumItemId, e.SemesterNumber })
                      .IsUnique()
                      .HasDatabaseName("ux_curriculum_semester_load_item_semester");
            });

            // Нагрузка: закрепление дисциплины за преподавателем.
            // Таблица workload уже существует в исходной схеме; добавляем
            // в неё явную ссылку на дисциплину (discipline).
            modelBuilder.Entity<Workload>(entity =>
            {
                entity.ToTable("workload");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_workload");
                entity.Property(e => e.TeacherId).HasColumnName("users");
                entity.Property(e => e.DisciplineId).HasColumnName("discipline");
                entity.Property(e => e.CurriculumId).HasColumnName("curriculum");
                entity.Property(e => e.GroupId).HasColumnName("group_");
                entity.Property(e => e.SubgroupId).HasColumnName("subgroup");
                entity.Property(e => e.TypeFasteningId).HasColumnName("type_fastening");
                entity.Property(e => e.TypeLessonsId).HasColumnName("type_lessons");
                entity.Property(e => e.SemesterNumber).HasColumnName("semester");
                entity.Property(e => e.TotalQuantityHours).HasColumnName("total_quantity_hours");

                entity.HasOne(e => e.Teacher)
                      .WithMany()
                      .HasForeignKey(e => e.TeacherId)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Discipline)
                      .WithMany()
                      .HasForeignKey(e => e.DisciplineId)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Curriculum)
                      .WithMany()
                      .HasForeignKey(e => e.CurriculumId)
                      .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(e => e.Group)
                      .WithMany()
                      .HasForeignKey(e => e.GroupId)
                      .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(e => e.Subgroup)
                      .WithMany()
                      .HasForeignKey(e => e.SubgroupId)
                      .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => new { e.TeacherId, e.DisciplineId })
                      .HasDatabaseName("idx_workload_teacher_discipline");
            });

            // Допуск преподавателя к специальностям: если за преподавателем
            // закреплена хотя бы одна специальность, он может вести только
            // группы этих специальностей.
            modelBuilder.Entity<TeacherSpecialization>(entity =>
            {
                entity.ToTable("teacher_specialization");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_teacher_specialization");
                entity.Property(e => e.TeacherId).HasColumnName("users");
                entity.Property(e => e.SpecializationId).HasColumnName("specialization");

                entity.HasOne(e => e.Teacher)
                      .WithMany()
                      .HasForeignKey(e => e.TeacherId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Specialization)
                      .WithMany()
                      .HasForeignKey(e => e.SpecializationId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.TeacherId, e.SpecializationId })
                      .IsUnique()
                      .HasDatabaseName("ux_teacher_specialization");
            });

            // Классные руководители групп (M17): одна запись на группу.
            modelBuilder.Entity<ClassTeacher>(entity =>
            {
                entity.ToTable("class_teacher");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_class_teacher");
                entity.Property(e => e.GroupId).HasColumnName("group_");
                entity.Property(e => e.TeacherId).HasColumnName("teacher");

                entity.HasOne(e => e.Group)
                      .WithMany()
                      .HasForeignKey(e => e.GroupId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Teacher)
                      .WithMany()
                      .HasForeignKey(e => e.TeacherId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => e.GroupId)
                      .IsUnique()
                      .HasDatabaseName("ux_class_teacher_group");
                entity.HasIndex(e => e.TeacherId)
                      .HasDatabaseName("idx_class_teacher_teacher");
            });

            // Сообщения преподавателей методистам (таблица note уже есть
            // в исходной схеме).
            modelBuilder.Entity<Note>(entity =>
            {
                entity.ToTable("note");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id_note");
                entity.Property(e => e.SenderId).HasColumnName("sender");
                entity.Property(e => e.RecipientId).HasColumnName("recipient");
                entity.Property(e => e.Description).HasColumnName("description");
                entity.Property(e => e.CreatedAt)
                      .HasColumnName("created_at")
                      .HasColumnType("timestamp without time zone")
                      .HasConversion(utcDateTime);
                entity.Property(e => e.Status).HasColumnName("status_note").HasDefaultValue(0);
                // Статус 2 — «выполнено» (уведомление уходит в архив).
                entity.Property(e => e.CompletedAt)
                      .HasColumnName("completed_at")
                      .HasColumnType("timestamp without time zone")
                      .HasConversion(utcNullableDateTime);
                entity.Property(e => e.CompletedBy).HasColumnName("completed_by");
                entity.Property(e => e.Kind)
                      .HasColumnName("kind")
                      .HasMaxLength(32);
                entity.Property(e => e.LessonDate)
                      .HasColumnName("lesson_date")
                      .HasColumnType("date");
                entity.Property(e => e.LessonNumber)
                      .HasColumnName("lesson_number")
                      .HasMaxLength(12);
                entity.Property(e => e.GroupName)
                      .HasColumnName("group_name")
                      .HasMaxLength(128);

                entity.HasOne(e => e.Sender)
                      .WithMany()
                      .HasForeignKey(e => e.SenderId)
                      .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(e => e.Recipient)
                      .WithMany()
                      .HasForeignKey(e => e.RecipientId)
                      .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => e.RecipientId)
                      .HasDatabaseName("idx_note_recipient");
                entity.HasIndex(e => new { e.RecipientId, e.Status })
                      .HasDatabaseName("idx_note_recipient_status");
            });
        }

    }
}
